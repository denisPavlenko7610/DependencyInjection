using System;
using System.Collections.Generic;

namespace RD.DependencyInjection.Demo
{
	/// <summary>Collects lifecycle events from demo services so pages can display them.</summary>
	internal sealed class LifecycleLog
	{
		private readonly Queue<(string Text, LogKind Kind)> _pending = new();

		public void Write(string text, LogKind kind) => _pending.Enqueue((text, kind));

		public bool TryRead(out (string Text, LogKind Kind) entry) => _pending.TryDequeue(out entry);
	}

	internal enum LogKind
	{
		Create,
		Dispose,
		Scope,
		Info,
	}

	/// <summary>The name of the scope a service lives in. Each child scope overrides it.</summary>
	internal sealed class ScopeLabel
	{
		public ScopeLabel(string name) => Name = name;
		public string Name { get; }
	}

	/// <summary>Base class for the scope-tree services: logs construction and disposal.</summary>
	internal abstract class TrackedService : IDisposable
	{
		private readonly LifecycleLog _log;
		private readonly string _scope;

		protected TrackedService(LifecycleLog log, ScopeLabel scope)
		{
			_log = log;
			_scope = scope.Name;
			_log.Write($"new {GetType().Name}  ·  {_scope}", LogKind.Create);
		}

		public void Dispose() => _log.Write($"Dispose {GetType().Name}  ·  {_scope}", LogKind.Dispose);
	}

	internal sealed class AudioService : TrackedService
	{
		public AudioService(LifecycleLog log, ScopeLabel scope) : base(log, scope)
		{
		}
	}

	internal sealed class SaveSystem : TrackedService
	{
		public SaveSystem(LifecycleLog log, ScopeLabel scope) : base(log, scope)
		{
		}
	}

	internal sealed class SessionState : TrackedService
	{
		public SessionState(LifecycleLog log, ScopeLabel scope, SaveSystem save) : base(log, scope)
		{
		}
	}

	internal sealed class MatchTimer : TrackedService
	{
		public MatchTimer(LifecycleLog log, ScopeLabel scope, SessionState session) : base(log, scope)
		{
		}
	}

	internal sealed class PlayerStats : TrackedService
	{
		public PlayerStats(LifecycleLog log, ScopeLabel scope, SessionState session) : base(log, scope)
		{
		}
	}

	internal sealed class PlayerInput : TrackedService
	{
		public PlayerInput(LifecycleLog log, ScopeLabel scope, AudioService audio) : base(log, scope)
		{
		}
	}
}
