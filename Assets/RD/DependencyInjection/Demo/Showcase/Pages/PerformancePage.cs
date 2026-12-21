using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Demo
{
	/// <summary>Measures resolve and scope operations live on this device, a few milliseconds every frame.</summary>
	internal sealed class PerformancePage : ShowcasePage
	{
		private const double FrameBudgetMilliseconds = 4.0;
		private const int Batch = 64;
		private const float RefreshSeconds = 0.5f;

		private static readonly (string Title, string Text)[] Facts =
		{
			("Cached lookups", "Each scope remembers where a service lives, so repeated resolves skip the parent walk."),
			("Checked once", "Lifetimes, cycles and missing services are validated when the scope is built, not on every resolve."),
			("Cheap scopes", "A level or player scope is created, used and disposed in tens of microseconds."),
		};

		private readonly Workload[] _workloads;
		private Container _root;
		private Container _scope;
		private Button _toggle;
		private Label _summary;
		private bool _running = true;
		private float _nextRefresh;

		public PerformancePage()
		{
			_workloads = new[]
			{
				new Workload("Resolve Singleton", "root.Resolve<IClock>()", ShowcaseUI.Singleton, () => _scope.Resolve<IClock>()),
				new Workload("Resolve Scoped", "scope.Resolve<PlayerProfile>()", ShowcaseUI.Scoped, () => _scope.Resolve<PlayerProfile>()),
				new Workload("Resolve Transient graph", "scope.Resolve<DamageEvent>()  · 3 dependencies", ShowcaseUI.Transient, () => _scope.Resolve<DamageEvent>()),
				new Workload("Create + dispose scope", "root.CreateScope(...) and Resolve, then Dispose", ShowcaseUI.Violet, CreateAndDisposeScope),
			};
		}

		public override string Title => "Performance";

		public override string Subtitle => "Measured live on this device, right now. Cached services resolve in a fraction of a microsecond.";

		public override string Snippet => "using Container level = root.CreateScope(b => b.Register<PlayerProfile>(Lifetime.Scoped));";

		public override int LiveScopes => _root == null ? 0 : 2;

		protected override void Construct(VisualElement root)
		{
			root.AddToClassList("page--column");
			VisualElement card = ShowcaseUI.Card("LIVE BENCHMARK");
			VisualElement header = ShowcaseUI.Box("bench-row", "bench-row--header");
			header.Add(ShowcaseUI.Text("Operation", "bench-name"));
			header.Add(ShowcaseUI.Text("Relative time", "bench-bar-head"));
			header.Add(ShowcaseUI.Text("ns / op", "bench-value"));
			header.Add(ShowcaseUI.Text("ops / s", "bench-value"));
			card.Add(header);

			foreach (Workload workload in _workloads)
			{
				VisualElement row = ShowcaseUI.Box("bench-row");
				VisualElement names = ShowcaseUI.Box("bench-name");
				names.Add(ShowcaseUI.Text(workload.Name, "bench-title"));
				names.Add(ShowcaseUI.Text(workload.Code, "bench-code"));
				row.Add(names);
				VisualElement track = ShowcaseUI.Box("bench-track");
				workload.Bar = ShowcaseUI.Box("bench-bar");
				workload.Bar.style.backgroundColor = workload.Color;
				track.Add(workload.Bar);
				row.Add(track);
				workload.Nanoseconds = ShowcaseUI.Text("…", "bench-value", "bench-value--strong");
				workload.Throughput = ShowcaseUI.Text("…", "bench-value");
				row.Add(workload.Nanoseconds);
				row.Add(workload.Throughput);
				card.Add(row);
			}

			VisualElement controls = ShowcaseUI.Box("btn-row", "spaced");
			_toggle = ShowcaseUI.Button("Pause", Toggle, "btn--small");
			controls.Add(_toggle);
			controls.Add(ShowcaseUI.Button("Reset", Reset, "btn--small"));
			card.Add(controls);
			_summary = ShowcaseUI.Text(string.Empty, "muted");
			card.Add(_summary);
			card.Add(ShowcaseUI.Text("Editor numbers include Mono JIT and editor overhead. IL2CPP players are typically faster.", "muted"));
			root.Add(card);

			VisualElement facts = ShowcaseUI.Box("stat-row", "grow");
			foreach ((string title, string text) in Facts)
			{
				VisualElement tile = ShowcaseUI.Box("stat-tile", "fact-tile");
				tile.Add(ShowcaseUI.Text(title, "fact-title"));
				tile.Add(ShowcaseUI.Text(text, "stat-label"));
				facts.Add(tile);
			}
			root.Add(facts);
			Rebuild();
		}

		public override void Enter() => Reset();

		public override void Tick()
		{
			if (!_running || _root == null)
			{
				return;
			}
			double slice = FrameBudgetMilliseconds / _workloads.Length;
			foreach (Workload workload in _workloads)
			{
				workload.Run(slice);
			}
			if (Time.unscaledTime >= _nextRefresh)
			{
				_nextRefresh = Time.unscaledTime + RefreshSeconds;
				Refresh();
			}
		}

		public override void Dispose()
		{
			_root?.Dispose();
			_root = null;
		}

		private void Rebuild()
		{
			_root?.Dispose();
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<IClock, GameClock>(Lifetime.Singleton);
			builder.Register<PlayerProfile>(Lifetime.Scoped);
			builder.Register<DamageEvent>(Lifetime.Transient);
			builder.Register<DamageSource>(Lifetime.Transient);
			builder.Register<HitPoint>(Lifetime.Transient);
			_root = builder.Build("Performance");
			_scope = _root.CreateScope(null, "Benchmark scope");
		}

		private void CreateAndDisposeScope()
		{
			using Container level = _scope.CreateScope(LevelRegistrations, "Level");
			level.Resolve<LevelData>();
		}

		private static void LevelRegistrations(ContainerBuilder builder) => builder.Register<LevelData>(Lifetime.Scoped);

		private void Toggle()
		{
			_running = !_running;
			_toggle.text = _running ? "Pause" : "Resume";
		}

		private void Reset()
		{
			foreach (Workload workload in _workloads)
			{
				workload.Reset();
			}
			_nextRefresh = 0f;
		}

		private void Refresh()
		{
			double slowest = 1.0;
			foreach (Workload workload in _workloads)
			{
				slowest = Math.Max(slowest, workload.NanosecondsPerOperation);
			}
			long total = 0;
			foreach (Workload workload in _workloads)
			{
				double ns = workload.NanosecondsPerOperation;
				workload.Bar.style.width = Length.Percent((float)Math.Max(1.5, ns / slowest * 100.0));
				workload.Nanoseconds.text = ns > 0 ? ns.ToString("N0") : "…";
				workload.Throughput.text = ns > 0 ? FormatRate(1e9 / ns) : "…";
				total += workload.Operations;
			}
			_summary.text = $"{total:N0} operations measured  ·  {FrameBudgetMilliseconds:0} ms of each frame";
		}

		private static string FormatRate(double rate) => rate >= 1e6 ? $"{rate / 1e6:0.0} M" : rate >= 1e3 ? $"{rate / 1e3:0} K" : $"{rate:0}";

		private sealed class Workload
		{
			private readonly Action _operation;
			private long _ticks;

			public Workload(string name, string code, Color color, Action operation)
			{
				Name = name;
				Code = code;
				Color = color;
				_operation = operation;
			}

			public string Name { get; }
			public string Code { get; }
			public Color Color { get; }
			public long Operations { get; private set; }
			public VisualElement Bar { get; set; }
			public Label Nanoseconds { get; set; }
			public Label Throughput { get; set; }

			public double NanosecondsPerOperation =>
				Operations == 0 ? 0 : _ticks * (1e9 / Stopwatch.Frequency) / Operations;

			public void Run(double milliseconds)
			{
				long budget = (long)(milliseconds * Stopwatch.Frequency / 1000.0);
				long start = Stopwatch.GetTimestamp();
				long now = start;
				int count = 0;
				while (now - start < budget)
				{
					for (int index = 0; index < Batch; index++)
					{
						_operation();
					}
					count += Batch;
					now = Stopwatch.GetTimestamp();
				}
				_ticks += now - start;
				Operations += count;
			}

			public void Reset()
			{
				_ticks = 0;
				Operations = 0;
			}
		}
	}

	internal interface IClock
	{
		float Now { get; }
	}

	internal sealed class GameClock : IClock
	{
		public float Now => 0f;
	}

	internal sealed class PlayerProfile
	{
		public PlayerProfile(IClock clock)
		{
		}
	}

	internal sealed class DamageSource
	{
		public DamageSource(IClock clock)
		{
		}
	}

	internal sealed class HitPoint
	{
	}

	internal sealed class DamageEvent
	{
		public DamageEvent(DamageSource source, HitPoint point, PlayerProfile profile)
		{
		}
	}

	internal sealed class LevelData
	{
		public LevelData(PlayerProfile profile, IClock clock)
		{
		}
	}
}
