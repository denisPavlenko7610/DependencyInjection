using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace RD.DependencyInjection
{
	/// <summary>A value given by WithParameter, matched to a constructor parameter by name or exact type.</summary>
	internal readonly struct SuppliedParameter
	{
		internal readonly string Name;
		internal readonly Type Type;
		internal readonly object Value;

		internal SuppliedParameter(string name, Type type, object value)
		{
			Name = name;
			Type = type;
			Value = value;
		}
	}

	internal sealed class ConstructorPlan
	{
		// Reflection results never change, so every scope that registers a type shares them.
		private static readonly ConcurrentDictionary<Type, (ConstructorInfo, ParameterInfo[], ServiceKey[])> Cache = new();
		private static readonly Func<Type, (ConstructorInfo, ParameterInfo[], ServiceKey[])> Reflect = Select;
		private object[] _spare;

		internal readonly ConstructorInfo Constructor;
		internal readonly ServiceKey[] Parameters;
		/// <summary>Supplied values aligned with Parameters, or null when the container resolves all of them.</summary>
		internal readonly object[] Values;
		internal readonly ServiceKey[] Dependencies;

		internal ConstructorPlan(Type type, SuppliedParameter[] supplied)
		{
			(ConstructorInfo constructor, ParameterInfo[] declared, ServiceKey[] parameters) = Cache.GetOrAdd(type, Reflect);
			Constructor = constructor;
			Parameters = parameters;
			Dependencies = Parameters;
			if (supplied != null)
			{
				Supply(type, declared, supplied, out Values, out Dependencies);
			}
		}

		/// <summary>An argument buffer, reused between constructions. A reentrant construction allocates its own.</summary>
		internal object[] RentArguments()
		{
			object[] arguments = _spare ?? (Parameters.Length == 0 ? Array.Empty<object>() : new object[Parameters.Length]);
			_spare = null;
			return arguments;
		}

		internal void ReturnArguments(object[] arguments)
		{
			Array.Clear(arguments, 0, arguments.Length);
			_spare = arguments;
		}

		private static (ConstructorInfo, ParameterInfo[], ServiceKey[]) Select(Type type)
		{
			ConstructorInfo[] constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic |
				BindingFlags.Instance);
			ConstructorInfo selected = null;
			ConstructorInfo publicConstructor = null;
			int publicCount = 0;
			foreach (ConstructorInfo constructor in constructors)
			{
				if (constructor.IsPublic)
				{
					publicConstructor = constructor;
					publicCount++;
				}
				if (constructor.IsDefined(typeof(InjectAttribute), false))
				{
					if (selected != null)
					{
						throw new InvalidOperationException($"Invalid constructor for '{type}': multiple [Inject] constructors.");
					}
					selected = constructor;
				}
			}

			if (constructors.Length == 0)
			{
				throw new InvalidOperationException(
					$"Invalid constructor for '{type}': none found. In IL2CPP builds managed stripping removes unmarked constructors; " +
					"mark it with [Inject] or preserve the type in link.xml.");
			}

			ConstructorInfo constructorInfo = selected ?? (publicCount == 1 ? publicConstructor : throw new InvalidOperationException(
				$"Invalid constructor for '{type}': select one [Inject] constructor or provide one public constructor."));
			return (constructorInfo, constructorInfo.GetParameters(), InjectionPlan.Parameters(constructorInfo));
		}

		private void Supply(Type type, ParameterInfo[] declared, SuppliedParameter[] supplied, out object[] values,
			out ServiceKey[] dependencies)
		{
			values = new object[declared.Length];
			foreach (SuppliedParameter value in supplied)
			{
				int match = -1;
				for (int index = 0; index < declared.Length; index++)
				{
					if (value.Name != null ? declared[index].Name != value.Name : declared[index].ParameterType != value.Type)
					{
						continue;
					}
					if (match >= 0)
					{
						throw new InvalidOperationException(
							$"WithParameter<{value.Type.Name}> matches several parameters of '{type}'. Pass the parameter name.");
					}
					match = index;
				}

				string label = value.Name ?? value.Type.Name;
				if (match < 0)
				{
					throw new InvalidOperationException($"WithParameter '{label}' matches no constructor parameter of '{type}'.");
				}
				if (values[match] != null || !declared[match].ParameterType.IsInstanceOfType(value.Value))
				{
					throw new InvalidOperationException(
						$"WithParameter '{label}' of '{type}' is supplied twice or has an incompatible type.");
				}
				values[match] = value.Value;
			}

			List<ServiceKey> resolved = new List<ServiceKey>();
			for (int index = 0; index < Parameters.Length; index++)
			{
				if (values[index] == null)
				{
					resolved.Add(Parameters[index]);
				}
			}
			dependencies = resolved.ToArray();
		}
	}

	internal sealed class InjectionPlan
	{
		internal readonly (MethodInfo Method, ServiceKey[] Parameters)[] Methods;

		internal InjectionPlan(Type type)
		{
			Stack<Type> hierarchy = new Stack<Type>();
			for (Type current = type; current != null; current = current.BaseType)
			{
				hierarchy.Push(current);
			}

			List<(MethodInfo, ServiceKey[])> methods = new List<(MethodInfo, ServiceKey[])>();
			Dictionary<MethodInfo, int> slots = new Dictionary<MethodInfo, int>();
			foreach (Type level in hierarchy)
			{
				MethodInfo[] declared = level.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
					BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
				Array.Sort(declared, (first, second) => first.MetadataToken.CompareTo(second.MetadataToken));
				foreach (MethodInfo method in declared)
				{
					if (!method.IsDefined(typeof(InjectAttribute), false))
					{
						continue;
					}
					if (method.IsStatic || method.IsGenericMethod || method.ReturnType != typeof(void) ||
					    method.IsDefined(typeof(System.Runtime.CompilerServices.AsyncStateMachineAttribute), false))
					{
						throw new InvalidOperationException($"Invalid injection method '{level}.{method.Name}': expected a synchronous, non-generic instance void method.");
					}

					(MethodInfo method, ServiceKey[]) invocation = (method, Parameters(method));
					MethodInfo slot = method.GetBaseDefinition();
					if (slots.TryGetValue(slot, out int index))
					{
						methods[index] = invocation;
					}
					else
					{
						slots.Add(slot, methods.Count);
						methods.Add(invocation);
					}
				}
			}
			Methods = methods.ToArray();
		}

		internal static ServiceKey[] Parameters(MethodBase method)
		{
			ParameterInfo[] parameters = method.GetParameters();
			ServiceKey[] result = new ServiceKey[parameters.Length];
			for (int index = 0; index < parameters.Length; index++)
			{
				ParameterInfo parameter = parameters[index];
				Type type = parameter.ParameterType;
				if (type.IsByRef || type.IsByRefLike || type.IsPointer || type.ContainsGenericParameters)
				{
					throw new InvalidOperationException($"Invalid injection parameter '{parameter.Name}' on '{method}'.");
				}
				result[index] = new ServiceKey(type, parameter.GetCustomAttribute<InjectKeyAttribute>()?.Key);
			}
			return result;
		}

		internal static object Invoke(MethodBase method, object target, object[] arguments)
		{
			try
			{
				return method is ConstructorInfo constructor
					? constructor.Invoke(arguments) : ((MethodInfo)method).Invoke(target, arguments);
			}
			catch (TargetInvocationException exception) when (exception.InnerException != null)
			{
				ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
				throw;
			}
		}
	}
}
