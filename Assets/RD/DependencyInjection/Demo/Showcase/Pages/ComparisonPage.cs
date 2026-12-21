using UnityEngine.UIElements;

namespace RD.DependencyInjection.Demo
{
	/// <summary>Feature comparison with other Unity containers, taken from their official documentation.</summary>
	internal sealed class ComparisonPage : ShowcasePage
	{
		private const string Yes = "Yes";
		private const string No = "—";
		private const string Partial = "Partial";

		private static readonly string[] Columns = { "RD DI", "VContainer", "Zenject", "Reflex" };

		private static readonly (string Feature, string[] Values)[] Rows =
		{
			("Constructor and method injection", new[] { Yes, Yes, Yes, Yes }),
			("Field and property injection", new[] { No, Yes, Yes, Yes }),
			("Singleton, scoped and transient", new[] { Yes, Yes, Yes, Yes }),
			("Child scopes created from code", new[] { Yes, Yes, Yes, Yes }),
			("Scene and prefab scopes", new[] { Yes, Yes, Yes, Yes }),
			("Plain C# entry points (Start, Tick)", new[] { Yes, Yes, Yes, No }),
			("Keyed registrations", new[] { Yes, Yes, Yes, No }),
			("Collections of all registrations", new[] { Yes, Yes, Yes, Yes }),
			("Factories with runtime arguments", new[] { Yes, Yes, Yes, Partial }),
			("Captive dependency check", new[] { Yes, No, No, No }),
			("Editor tool", new[] { "Live scope tree", "Graph, opt-in", "Scene validation", "Debugger, opt-in" }),
		};

		public override string Title => "How it compares";

		public override string Subtitle => "The features you use every day, next to the containers you may already know.";

		public override string Snippet => "Singleton → Scoped is rejected at build: \"Captive dependency: a Singleton cannot capture Scoped …\"";

		protected override void Construct(VisualElement root)
		{
			root.AddToClassList("page--column");
			VisualElement card = ShowcaseUI.Card(null, "grow");
			VisualElement header = ShowcaseUI.Box("compare-row", "compare-row--header");
			header.Add(ShowcaseUI.Text("Feature", "compare-feature"));
			for (int column = 0; column < Columns.Length; column++)
			{
				VisualElement cell = ShowcaseUI.Box("compare-cell");
				cell.EnableInClassList("compare-cell--ours", column == 0);
				cell.Add(ShowcaseUI.Text(Columns[column], "compare-head"));
				header.Add(cell);
			}
			card.Add(header);

			foreach ((string feature, string[] values) in Rows)
			{
				VisualElement row = ShowcaseUI.Box("compare-row", "compare-row--body");
				row.Add(ShowcaseUI.Text(feature, "compare-feature"));
				for (int column = 0; column < values.Length; column++)
				{
					VisualElement cell = ShowcaseUI.Box("compare-cell");
					cell.EnableInClassList("compare-cell--ours", column == 0);
					string value = values[column];
					string kind = value == Yes ? "yes" : value == No ? "no" : value == Partial ? "partial" : "text";
					cell.Add(ShowcaseUI.Text(value, "compare-value", "compare-value--" + kind));
					row.Add(cell);
				}
				card.Add(row);
			}

			card.Add(ShowcaseUI.Text(
				"Sources: official documentation of VContainer, Zenject and Reflex, December 2026. " +
				"\"—\" means not provided or not documented. All four are good tools; pick the one that fits your project.",
				"muted"));
			root.Add(card);
		}
	}
}
