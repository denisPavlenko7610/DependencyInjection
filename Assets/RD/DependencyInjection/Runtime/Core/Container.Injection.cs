using System;
using System.Reflection;

namespace RD.DependencyInjection
{
	public sealed partial class Container
	{
		public void Inject(object instance, bool reinject = false)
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
				InjectMethods(instance, reinject);
			}
			finally
			{
				_tree.Operations--;
			}
		}

		private void InjectMethods(object instance, bool reinject)
		{
			Type type = instance.GetType();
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
				Func<IObjectResolver, object, Action> generated = FindGeneratedInjection(type);
				if (generated != null)
				{
					methodName = "generated methods";
					Action invoke = generated(this, instance) ??
						throw Failure("Generated injection binder returned null.");
					invoked = true;
					invoke();
				}
				else
				{
					if (!_tree.Plans.TryGetValue(type, out InjectionPlan plan))
					{
						plan = new InjectionPlan(type);
						_tree.Plans.Add(type, plan);
					}
					object[][] arguments = new object[plan.Methods.Length][];
					for (int index = 0; index < arguments.Length; index++)
					{
						methodName = plan.Methods[index].Method.Name;
						arguments[index] = Arguments(plan.Methods[index].Parameters, false);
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
