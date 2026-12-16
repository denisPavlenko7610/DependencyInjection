using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace RD.DependencyInjection
{
	internal sealed class ConstructorPlan
	{
		internal readonly ConstructorInfo Constructor;
		internal readonly ServiceKey[] Parameters;

		internal ConstructorPlan(Type type)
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

			Constructor = selected ?? (publicCount == 1 ? publicConstructor : throw new InvalidOperationException(
				$"Invalid constructor for '{type}': select one [Inject] constructor or provide one public constructor."));
			Parameters = InjectionPlan.Parameters(Constructor);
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
