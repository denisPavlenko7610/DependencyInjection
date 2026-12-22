using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RD.DependencyInjection
{
	internal readonly struct ServiceKey : IEquatable<ServiceKey>
	{
		internal readonly Type Type;
		internal readonly object Key;

		internal ServiceKey(Type type, object key)
		{
			Type = type;
			Key = key;
		}

		public bool Equals(ServiceKey other) => Type == other.Type && Equals(Key, other.Key);
		public override bool Equals(object value) => value is ServiceKey other && Equals(other);
		// Runtime Type objects are unique, so an identity hash is exact and far cheaper than Type.GetHashCode on Mono.
		public override int GetHashCode()
		{
			int hash = RuntimeHelpers.GetHashCode(Type);
			return Key == null ? hash : hash * 31 ^ Key.GetHashCode();
		}
		public override string ToString() => Key == null ? Type.ToString() : $"{Type} (key: {Key})";
	}

	internal sealed class Registration
	{
		internal readonly Type Implementation;
		internal readonly Lifetime Lifetime;
		internal readonly Type[] Services;
		internal readonly object Key;
		internal readonly bool Override;
		internal readonly bool Collection;
		internal readonly bool Eager;
		internal readonly bool EntryPoint;
		internal readonly bool Unity;
		internal readonly Func<Container, IObjectResolver, object> Factory;
		internal readonly object Borrowed;
		internal readonly ConstructorPlan Constructor;
		internal readonly ServiceKey[] GeneratedDependencies;
		internal ServiceKey[] Dependencies => GeneratedDependencies ?? Constructor?.Dependencies;
		private readonly SuppliedParameter[] _supplied;
		internal readonly Dictionary<Type, Registration> Closed;

		internal Registration(Type implementation, Lifetime lifetime, Type[] services, object key,
			bool replace, bool collection, bool eager, bool entryPoint, bool unity,
			Func<Container, IObjectResolver, object> factory, object borrowed, ServiceKey[] generatedDependencies = null,
			SuppliedParameter[] supplied = null)
		{
			_supplied = supplied;
			Implementation = implementation;
			Lifetime = lifetime;
			Services = services;
			Key = key;
			Override = replace;
			Collection = collection;
			Eager = eager;
			EntryPoint = entryPoint;
			Unity = unity;
			Factory = factory;
			Borrowed = borrowed;
			GeneratedDependencies = generatedDependencies;
			if (implementation.IsGenericTypeDefinition)
			{
				Closed = new();
			}
			else if (factory == null && borrowed == null)
			{
				Constructor = new ConstructorPlan(implementation, supplied);
			}
		}

		internal Registration Close(Type requested)
		{
			if (Closed == null)
			{
				return this;
			}

			Type[] arguments = requested.GetGenericArguments();
			try
			{
				Type implementation = Implementation.MakeGenericType(arguments);
				if (!Closed.TryGetValue(implementation, out Registration registration))
				{
					registration = new Registration(implementation, Lifetime, Array.Empty<Type>(), Key,
						false, false, false, false, false, null, null, null, _supplied);
					Closed.Add(implementation, registration);
				}
				return registration;
			}
			catch (Exception exception) when (exception is ArgumentException or TypeLoadException or NotSupportedException)
			{
				throw new InvalidOperationException(
					$"Cannot close '{Implementation}' for '{requested}'. Check generic constraints and AOT preservation, or register the closed type explicitly.",
					exception);
			}
		}

		internal static bool IsAssignable(Type service, Type implementation)
		{
			if (!implementation.IsGenericTypeDefinition)
			{
				return !service.ContainsGenericParameters && service.IsAssignableFrom(implementation);
			}
			if (!service.IsGenericTypeDefinition)
			{
				return false;
			}

			Type[] parameters = implementation.GetGenericArguments();
			foreach (Type contract in implementation.GetInterfaces())
			{
				if (Matches(contract, service, parameters))
				{
					return true;
				}
			}
			for (Type type = implementation; type != null; type = type.BaseType)
			{
				if (Matches(type, service, parameters))
				{
					return true;
				}
			}
			return false;
		}

		private static bool Matches(Type candidate, Type service, Type[] parameters)
		{
			if (!candidate.IsGenericType || candidate.GetGenericTypeDefinition() != service)
			{
				return false;
			}
			Type[] arguments = candidate.GetGenericArguments();
			if (parameters.Length != arguments.Length)
			{
				return false;
			}
			for (int index = 0; index < arguments.Length; index++)
			{
				if (arguments[index] != parameters[index])
				{
					return false;
				}
			}
			return true;
		}
	}
}
