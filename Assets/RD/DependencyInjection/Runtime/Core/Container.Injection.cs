using System;
using System.Reflection;

namespace RD.DependencyInjection
{
	public sealed partial class Container
	{
		public void Inject(object instance, bool reinject = false) => Inject(instance, reinject, false);

		internal void Inject(object instance, bool reinject, bool singleton)
		{
			EnsureAlive();
			if (instance == null)
			{
				throw new ArgumentNullException(nameof(instance));
			}
			if (instance is UnityEngine.Object unityObject)
			{
				UnityThread.EnsureMainThread();
				if (unityObject == null)
				{
					throw Failure("Destroyed Unity object cannot be injected.");
				}
			}
			if (instance.GetType().IsValueType)
			{
				throw new ArgumentException("Method injection requires a reference type.", nameof(instance));
			}
			CheckRequestScope();
			_tree.Operations++;
			try
			{
				InjectMethods(instance, reinject, singleton);
			}
			finally
			{
				_tree.Operations--;
			}
		}

		private void InjectMethods(object instance, bool reinject, bool singleton)
		{
			Type type = instance.GetType();
			Func<IObjectResolver, object, Action> generated = FindGeneratedInjection(type);
			InjectionPlan plan = null;
			if (generated == null)
			{
				if (!_tree.Plans.TryGetValue(type, out plan))
				{
					try
					{
						plan = new InjectionPlan(type);
					}
					catch (Exception exception)
					{
						throw new InvalidOperationException(
							$"Injection failed in '{Name}' at '{type}'. Methods may have run: False.", exception);
					}
					_tree.Plans.Add(type, plan);
				}
				if (plan.Methods.Length == 0)
				{
					return;
				}
			}
			InjectionState state = _tree.Injected.GetOrCreateValue(instance);
			if (state.Running)
			{
				throw Failure($"Circular method injection for '{type}'.");
			}
			if (state.Completed && !reinject)
			{
				return;
			}
			if (state.Failed && !reinject)
			{
				throw Failure($"Previous injection of '{type}' failed after method invocation began.");
			}

			state.Running = true;
			string methodName = null;
			bool invoked = false;
			try
			{
				if (generated != null)
				{
					methodName = "generated methods";
					Action invoke = generated(ResolverFor(singleton), instance) ??
						throw Failure("Generated injection binder returned null.");
					invoked = true;
					invoke();
				}
				else
				{
					object[][] arguments = new object[plan.Methods.Length][];
					for (int index = 0; index < arguments.Length; index++)
					{
						methodName = plan.Methods[index].Method.Name;
						arguments[index] = Arguments(plan.Methods[index].Parameters, singleton);
					}

					for (int index = 0; index < arguments.Length; index++)
					{
						MethodInfo method = plan.Methods[index].Method;
						methodName = method.Name;
						invoked = true;
						InjectionPlan.Invoke(method, instance, arguments[index]);
					}
				}
				state.Completed = true;
				state.Failed = false;
			}
			catch (Exception exception)
			{
				if (invoked)
				{
					state.Completed = false;
					state.Failed = true;
				}
				throw new InvalidOperationException(
					$"Injection failed in '{Name}' at '{type}.{methodName}'. Methods may have run: {invoked}.", exception);
			}
			finally
			{
				state.Running = false;
			}
		}

		private void CheckRequestScope()
		{
			if (_tree.Frames.Count != 0 && !IsAncestorOf(_tree.Frames[^1].Scope))
			{
				throw Failure($"Captive dependency: '{_tree.Frames[^1].Scope.Name}' cannot access '{Name}'.");
			}
		}

		private sealed class InjectionState
		{
			internal bool Running;
			internal bool Completed;
			internal bool Failed;
		}
	}
}
