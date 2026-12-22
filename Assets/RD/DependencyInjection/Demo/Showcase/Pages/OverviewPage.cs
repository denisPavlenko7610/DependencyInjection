using UnityEngine;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Demo
{
	/// <summary>What RD DI is for, at a glance: headline numbers and six advantages.</summary>
	internal sealed class OverviewPage : ShowcasePage
	{
		private static readonly (string Value, string Label)[] Stats =
		{
			("Build time", "where wiring mistakes are caught"),
			("0", "third-party dependencies"),
			("62", "automated Edit and Play Mode tests"),
			("100%", "C# source included"),
		};

		private static readonly (string Glyph, string Title, string Text, Color Color)[] Features =
		{
			("!", "Fails fast, explains why",
				"Missing services, cycles, captive lifetimes and accidental shadowing are rejected when a scope is built. Every error carries the full dependency path.",
				ShowcaseUI.Pink),
			("↺", "Honest ownership",
				"A scope disposes only what it created: children first, in reverse order. Instances you pass in stay yours.",
				ShowcaseUI.Scoped),
			("▶", "Unity-native scopes",
				"LifetimeScope for scenes and prefabs. Plain C# entry points get Initialize, Start, Tick and Dispose without MonoBehaviours.",
				ShowcaseUI.Accent),
			("◉", "See every scope live",
				"Window → RD → Dependency Injection shows active scopes, registrations, cached instances and who provides each dependency.",
				ShowcaseUI.Cyan),
			("≡", "Everything you expect",
				"Singleton, scoped and transient. Keys, collections, open generics, factories with arguments and method injection.",
				ShowcaseUI.Singleton),
			("{ }", "Small and readable",
				"No packages to install, full source, IL2CPP ready with a link.xml sample. Built for Unity 6.",
				ShowcaseUI.Violet),
		};

		private readonly VisualElement[] _cards = new VisualElement[Features.Length];

		public override string Title => "Why RD DI";

		public override string Subtitle => "Scoped dependency injection for Unity 6 that catches mistakes before you press Play.";

		public override string Snippet => "builder.Register<IScoreService, ScoreService>(Lifetime.Singleton);";

		protected override void Construct(VisualElement root)
		{
			root.AddToClassList("page--column");
			VisualElement stats = ShowcaseUI.Box("stat-row");
			foreach ((string value, string label) in Stats)
			{
				VisualElement tile = ShowcaseUI.Box("stat-tile");
				tile.Add(ShowcaseUI.Text(value, "stat-value"));
				tile.Add(ShowcaseUI.Text(label, "stat-label"));
				stats.Add(tile);
			}
			root.Add(stats);

			VisualElement grid = ShowcaseUI.Box("feature-grid");
			for (int index = 0; index < Features.Length; index++)
			{
				(string glyph, string title, string text, Color color) = Features[index];
				VisualElement card = ShowcaseUI.Box("feature");
				card.style.borderLeftColor = color;
				VisualElement header = ShowcaseUI.Box("feature-header");
				Label icon = ShowcaseUI.Text(glyph, "feature-glyph");
				icon.style.color = color;
				icon.style.backgroundColor = new Color(color.r, color.g, color.b, 0.16f);
				header.Add(icon);
				header.Add(ShowcaseUI.Text(title, "feature-title"));
				card.Add(header);
				card.Add(ShowcaseUI.Text(text, "feature-text"));
				grid.Add(card);
				_cards[index] = card;
			}
			root.Add(grid);
		}

		public override void Enter()
		{
			for (int index = 0; index < _cards.Length; index++)
			{
				VisualElement card = _cards[index];
				card.AddToClassList("feature--hidden");
				card.schedule.Execute(() => card.RemoveFromClassList("feature--hidden")).ExecuteLater(120 + index * 90);
			}
		}
	}
}
