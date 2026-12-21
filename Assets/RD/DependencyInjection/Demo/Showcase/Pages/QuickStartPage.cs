using UnityEngine.UIElements;

namespace RD.DependencyInjection.Demo
{
	/// <summary>Three steps from an empty scene to running game code, plus the object graph they produce.</summary>
	internal sealed class QuickStartPage : ShowcasePage
	{
		private const float StepSeconds = 1.1f;

		private static readonly (string Title, string Text, string Code, string Outcome)[] Steps =
		{
			("Register", "Add a LifetimeScope to the scene and list what it provides.",
				"class GameScope : LifetimeScope\n" +
				"{\n" +
				"  protected override void Configure(\n" +
				"      ContainerBuilder builder)\n" +
				"  {\n" +
				"    builder.Register<IScore, Score>(\n" +
				"        Lifetime.Singleton);\n" +
				"    builder.RegisterComponentInHierarchy<Hud>();\n" +
				"    builder.RegisterEntryPoint<GameLoop>();\n" +
				"  }\n" +
				"}",
				"Checked when the scope is built: missing services, cycles and captive lifetimes throw here."),
			("Inject", "Plain C# classes ask for what they need in the constructor.",
				"class Score : IScore\n" +
				"{\n" +
				"  readonly Hud _hud;\n\n" +
				"  public Score(Hud hud) => _hud = hud;\n\n" +
				"  public void Add(int points) =>\n" +
				"      _hud.Show(points);\n" +
				"}",
				"No attributes and no service locator. The class stays testable with plain new."),
			("Run", "Entry points start and tick with the scope and are disposed with it.",
				"class GameLoop : IStartable, ITickable\n" +
				"{\n" +
				"  readonly IScore _score;\n\n" +
				"  public GameLoop(IScore score) =>\n" +
				"      _score = score;\n\n" +
				"  public void Start() => _score.Add(0);\n" +
				"  public void Tick() { /* every frame */ }\n" +
				"}",
				"No MonoBehaviour needed. Tick runs every frame until the scope closes."),
		};

		private static readonly (string Name, string Kind)[] Flow =
		{
			("Scene", "Unity"),
			("GameScope", "LifetimeScope"),
			("Container", "built on Awake"),
			("GameLoop", "entry point"),
			("Score", "Singleton"),
			("Hud", "scene component"),
		};

		private readonly VisualElement[] _steps = new VisualElement[Steps.Length];
		private readonly VisualElement[] _nodes = new VisualElement[Flow.Length];
		private float _time;

		public override string Title => "Quick start";

		public override string Subtitle => "Three steps from an empty scene to running game code. No MonoBehaviour glue.";

		public override string Snippet => "builder.RegisterEntryPoint<GameLoop>();";

		protected override void Construct(VisualElement root)
		{
			root.AddToClassList("page--column");
			VisualElement row = ShowcaseUI.Box("step-row");
			for (int index = 0; index < Steps.Length; index++)
			{
				(string title, string text, string code, string outcome) = Steps[index];
				VisualElement card = ShowcaseUI.Card(null, "step");
				VisualElement header = ShowcaseUI.Box("step-header");
				header.Add(ShowcaseUI.Text((index + 1).ToString(), "step-number"));
				header.Add(ShowcaseUI.Text(title, "step-title"));
				card.Add(header);
				card.Add(ShowcaseUI.Text(text, "step-text"));
				Label snippet = ShowcaseUI.Code(code);
				snippet.AddToClassList("step-code");
				card.Add(snippet);
				card.Add(ShowcaseUI.Text("✓  " + outcome, "step-outcome"));
				row.Add(card);
				_steps[index] = card;
			}
			root.Add(row);

			VisualElement flowCard = ShowcaseUI.Card("WHAT YOU GET AT RUNTIME", "flow-card");
			VisualElement flow = ShowcaseUI.Box("flow");
			for (int index = 0; index < Flow.Length; index++)
			{
				if (index > 0)
				{
					flow.Add(ShowcaseUI.Text("→", "flow-arrow"));
				}
				VisualElement node = ShowcaseUI.Box("flow-node");
				node.Add(ShowcaseUI.Text(Flow[index].Name, "flow-name"));
				node.Add(ShowcaseUI.Text(Flow[index].Kind, "flow-kind"));
				flow.Add(node);
				_nodes[index] = node;
			}
			flowCard.Add(flow);
			flowCard.Add(ShowcaseUI.Text(
				"Closing the scope disposes GameLoop and Score in reverse order. Hud belongs to the scene, so it stays.",
				"muted"));
			root.Add(flowCard);
		}

		public override void Enter() => _time = 0;

		public override void Tick()
		{
			_time += UnityEngine.Time.unscaledDeltaTime;
			int step = (int)(_time / StepSeconds) % Steps.Length;
			for (int index = 0; index < _steps.Length; index++)
			{
				_steps[index].EnableInClassList("step--active", index == step);
			}
			int node = (int)(_time / (StepSeconds * 0.5f)) % (_nodes.Length + 2);
			for (int index = 0; index < _nodes.Length; index++)
			{
				_nodes[index].EnableInClassList("flow-node--lit", index <= node);
			}
		}
	}
}
