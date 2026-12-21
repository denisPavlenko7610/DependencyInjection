using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Demo
{
	/// <summary>Runs real broken compositions and shows the exact errors the container reports.</summary>
	internal sealed class DiagnosticsPage : ShowcasePage
	{
		private readonly List<Scenario> _scenarios = new();
		private readonly List<Button> _buttons = new();
		private VisualElement _console;
		private Label _type;
		private Label _message;
		private Label _path;
		private Label _broken;
		private Label _fix;
		private Label _timing;

		public DiagnosticsPage()
		{
			_scenarios.Add(new Scenario("Missing registration", "A constructor needs a service nobody registered.",
				"builder.Register<Shop>(Lifetime.Singleton);\n// Shop(IWallet wallet) — IWallet is not registered",
				"builder.Register<IWallet, Wallet>(Lifetime.Singleton);",
				() =>
				{
					ContainerBuilder builder = new ContainerBuilder();
					builder.Register<Shop>(Lifetime.Singleton);
					using Container scope = builder.Build("Diagnostics");
					scope.Resolve<Shop>();
				}));
			_scenarios.Add(new Scenario("Circular dependency", "Two services need each other. The cycle is caught before anything is created.",
				"builder.Register<Quests>(Lifetime.Singleton);   // Quests(Rewards)\nbuilder.Register<Rewards>(Lifetime.Singleton);  // Rewards(Quests)",
				"Break the cycle: move the shared state into a third service,\nor pass a Func<T> factory instead of the instance.",
				() =>
				{
					ContainerBuilder builder = new ContainerBuilder();
					builder.Register<Quests>(Lifetime.Singleton);
					builder.Register<Rewards>(Lifetime.Singleton);
					using Container scope = builder.Build("Diagnostics");
					scope.Resolve<Quests>();
				}));
			_scenarios.Add(new Scenario("Captive dependency", "A Singleton would keep a Scoped service alive forever.",
				"builder.Register<Leaderboard>(Lifetime.Singleton); // Leaderboard(MatchState)\nbuilder.Register<MatchState>(Lifetime.Scoped);",
				"Make the consumer Scoped too, or register the dependency\nin the same scope as a Singleton.",
				() =>
				{
					ContainerBuilder builder = new ContainerBuilder();
					builder.Register<Leaderboard>(Lifetime.Singleton);
					builder.Register<MatchState>(Lifetime.Scoped);
					using Container scope = builder.Build("Diagnostics");
					using Container match = scope.CreateScope(null, "Match");
					match.Resolve<Leaderboard>();
				}));
			_scenarios.Add(new Scenario("Duplicate registration", "Two single registrations for one service in the same scope.",
				"builder.Register<IWallet, Wallet>(Lifetime.Singleton);\nbuilder.Register<IWallet, CheatWallet>(Lifetime.Singleton);",
				"Mark every contribution .IntoCollection() and resolve\nIReadOnlyList<IWallet>, or keep a single registration.",
				() =>
				{
					ContainerBuilder builder = new ContainerBuilder();
					builder.Register<IWallet, Wallet>(Lifetime.Singleton);
					builder.Register<IWallet, CheatWallet>(Lifetime.Singleton);
					using Container scope = builder.Build("Diagnostics");
				}));
			_scenarios.Add(new Scenario("Accidental shadowing", "A child silently replacing a parent service is rejected.",
				"root:  builder.Register<IWallet, Wallet>(Lifetime.Singleton);\nchild: b.Register<IWallet, CheatWallet>(Lifetime.Scoped);",
				"State the intent: .Override() to replace the parent,\nor .IntoCollection() to add to it.",
				() =>
				{
					ContainerBuilder builder = new ContainerBuilder();
					builder.Register<IWallet, Wallet>(Lifetime.Singleton);
					using Container scope = builder.Build("Diagnostics");
					using Container child = scope.CreateScope(b => b.Register<IWallet, CheatWallet>(Lifetime.Scoped), "Cheats");
				}));
			_scenarios.Add(new Scenario("Use after dispose", "A closed scope refuses new work instead of resurrecting services.",
				"Container level = root.CreateScope(name: \"Level 1\");\nlevel.Dispose();\nlevel.Resolve<IWallet>();",
				"Keep references to scopes only as long as their owner lives.",
				() =>
				{
					ContainerBuilder builder = new ContainerBuilder();
					builder.Register<IWallet, Wallet>(Lifetime.Singleton);
					using Container scope = builder.Build("Diagnostics");
					Container level = scope.CreateScope(null, "Level 1");
					level.Dispose();
					level.Resolve<IWallet>();
				}));
			_scenarios.Add(new Scenario("Exception in a factory", "Your own exception propagates with the full resolution path attached.",
				"builder.RegisterFactory<IWallet>(_ => throw new\n    InvalidOperationException(\"Save file is corrupted\"), ...);",
				"The original exception is kept. Read the path from\nexception.Data[Container.DependencyPathDataKey].",
				() =>
				{
					ContainerBuilder builder = new ContainerBuilder();
					builder.Register<Shop>(Lifetime.Singleton);
					builder.RegisterFactory<IWallet>(_ => throw new InvalidOperationException("Save file is corrupted."), Lifetime.Singleton);
					using Container scope = builder.Build("Diagnostics");
					scope.Resolve<Shop>();
				}));
		}

		public override string Title => "Diagnostics";

		public override string Subtitle => "Mistakes fail fast with a precise message. Each button runs a real broken composition.";

		public override string Snippet => "catch (Exception e) { Debug.Log(e.Data[Container.DependencyPathDataKey]); }";

		protected override void Construct(VisualElement root)
		{
			root.AddToClassList("page--row");
			_buttons.Clear();
			VisualElement list = ShowcaseUI.Card("SCENARIOS", "scenario-card");
			for (int index = 0; index < _scenarios.Count; index++)
			{
				int scenario = index;
				Button button = ShowcaseUI.Button(string.Empty, () => Run(scenario), "scenario");
				button.Add(ShowcaseUI.Text(_scenarios[index].Name, "scenario-name"));
				button.Add(ShowcaseUI.Text(_scenarios[index].Description, "scenario-description"));
				_buttons.Add(button);
				list.Add(button);
			}
			root.Add(list);

			VisualElement side = ShowcaseUI.Box("grow");
			VisualElement brokenCard = ShowcaseUI.Card("COMPOSITION");
			_broken = ShowcaseUI.Code(string.Empty);
			brokenCard.Add(_broken);
			side.Add(brokenCard);

			_console = ShowcaseUI.Card("CONTAINER SAYS", "console");
			_type = ShowcaseUI.Text(string.Empty, "console-type");
			_message = ShowcaseUI.Text(string.Empty, "console-message");
			_path = ShowcaseUI.Text(string.Empty, "console-path");
			_timing = ShowcaseUI.Text(string.Empty, "muted");
			_console.Add(_type);
			_console.Add(_message);
			_console.Add(_path);
			_console.Add(_timing);
			side.Add(_console);

			VisualElement fixCard = ShowcaseUI.Card("FIX", "fix-card");
			_fix = ShowcaseUI.Code(string.Empty);
			fixCard.Add(_fix);
			side.Add(fixCard);
			root.Add(side);

			Run(0);
		}

		private void Run(int index)
		{
			Scenario scenario = _scenarios[index];
			for (int button = 0; button < _buttons.Count; button++)
			{
				_buttons[button].EnableInClassList("scenario--active", button == index);
			}
			_broken.text = scenario.Broken;
			_fix.text = scenario.Fix;

			Stopwatch watch = Stopwatch.StartNew();
			Exception failure = null;
			try
			{
				scenario.Action();
			}
			catch (Exception exception)
			{
				failure = exception;
			}
			watch.Stop();

			if (failure == null)
			{
				_type.text = "No exception";
				_message.text = "This scenario unexpectedly succeeded.";
				_path.text = string.Empty;
			}
			else
			{
				_type.text = failure.GetType().Name;
				_message.text = failure.Message;
				_path.text = DescribePath(failure);
			}
			_path.style.display = string.IsNullOrEmpty(_path.text) ? DisplayStyle.None : DisplayStyle.Flex;
			_timing.text = $"Detected in {watch.Elapsed.TotalMilliseconds:0.00} ms";
			ShowcaseUI.Flash(_console, "shake");
		}

		private static string DescribePath(Exception exception)
		{
			if (exception.Data[Container.DependencyPathDataKey] is not { } path)
			{
				return string.Empty;
			}
			if (path is IEnumerable sequence and not string)
			{
				List<string> parts = new List<string>();
				foreach (object part in sequence)
				{
					parts.Add(part?.ToString());
				}
				return "Path:  " + string.Join("  →  ", parts);
			}
			return "Path:  " + path;
		}

		private sealed class Scenario
		{
			public Scenario(string name, string description, string broken, string fix, Action action)
			{
				Name = name;
				Description = description;
				Broken = broken;
				Fix = fix;
				Action = action;
			}

			public string Name { get; }
			public string Description { get; }
			public string Broken { get; }
			public string Fix { get; }
			public Action Action { get; }
		}
	}

	internal interface IWallet
	{
	}

	internal sealed class Wallet : IWallet
	{
	}

	internal sealed class CheatWallet : IWallet
	{
	}

	internal sealed class Shop
	{
		public Shop(IWallet wallet)
		{
		}
	}

	internal sealed class Quests
	{
		public Quests(Rewards rewards)
		{
		}
	}

	internal sealed class Rewards
	{
		public Rewards(Quests quests)
		{
		}
	}

	internal sealed class MatchState
	{
	}

	internal sealed class Leaderboard
	{
		public Leaderboard(MatchState match)
		{
		}
	}
}
