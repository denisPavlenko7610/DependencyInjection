using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Demo
{
	/// <summary>A live tree of real containers: create child scopes, resolve them and close whole branches.</summary>
	internal sealed class ScopeTreePage : ShowcasePage
	{
		private const int MaxLogEntries = 16;

		private readonly LifecycleLog _log = new();
		private readonly List<Node> _nodes = new();
		private VisualElement _tree;
		private VisualElement _logList;
		private Node _root;
		private int _sessions;
		private int _players;

		public override string Title => "Scope tree";

		public override string Subtitle => "A live tree of real containers. Add a session or a player, resolve it, then close a branch and watch the log.";

		public override string Snippet => "Container player = session.CreateScope(b => b.Register<PlayerStats>(Lifetime.Scoped), \"Player 1\");";

		public override int LiveScopes => _nodes.Count;

		protected override void Construct(VisualElement root)
		{
			root.AddToClassList("page--row");
			VisualElement treeCard = ShowcaseUI.Card("SCOPE TREE", "grow");
			VisualElement toolbar = ShowcaseUI.Box("btn-row", "toolbar");
			toolbar.Add(ShowcaseUI.Button("+ Session", () => AddSession(), "btn--primary", "btn--small"));
			toolbar.Add(ShowcaseUI.Button("Close all sessions", CloseSessions, "btn--small"));
			toolbar.Add(ShowcaseUI.Button("Restart application", Restart, "btn--small", "btn--danger"));
			treeCard.Add(toolbar);
			ScrollView scroll = new ScrollView(ScrollViewMode.Vertical);
			scroll.AddToClassList("grow");
			_tree = ShowcaseUI.Box("tree");
			scroll.Add(_tree);
			treeCard.Add(scroll);
			treeCard.Add(ShowcaseUI.Text("Tip: in the Editor, open Window → RD → Dependency Injection to inspect these scopes.", "muted"));
			root.Add(treeCard);

			VisualElement side = ShowcaseUI.Box("side-column");
			VisualElement logCard = ShowcaseUI.Card("LIFECYCLE LOG", "grow");
			_logList = ShowcaseUI.Box("log-list");
			logCard.Add(_logList);
			side.Add(logCard);
			VisualElement legend = ShowcaseUI.Card("HOW TO READ IT");
			AddLegend(legend, Lifetime.Singleton, "one instance for the scope that registers it and all its children");
			AddLegend(legend, Lifetime.Scoped, "one instance per scope: every session and player gets its own");
			legend.Add(ShowcaseUI.Text(
				"Resolve creates what a scope needs. Close disposes everything that scope created, children first, in reverse order.",
				"muted"));
			side.Add(legend);
			root.Add(side);

			Restart();
		}

		public override void Tick()
		{
			while (_log.TryRead(out (string Text, LogKind Kind) entry))
			{
				Label line = ShowcaseUI.Text(entry.Text, "log-line", $"log-line--{entry.Kind.ToString().ToLowerInvariant()}");
				ShowcaseUI.Appear(_logList, line);
				line.BringToFront();
				while (_logList.childCount > MaxLogEntries)
				{
					_logList.RemoveAt(0);
				}
			}
		}

		public override void Dispose() => Close(_root);

		private static void AddLegend(VisualElement parent, Lifetime lifetime, string text)
		{
			VisualElement row = ShowcaseUI.Box("legend-row");
			row.Add(ShowcaseUI.Pill(lifetime));
			row.Add(ShowcaseUI.Text(text, "legend-text"));
			parent.Add(row);
		}

		private void Restart()
		{
			Close(_root);
			_tree.Clear();
			_sessions = 0;
			_players = 0;

			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterInstance(_log);
			builder.RegisterInstance(new ScopeLabel("Application"));
			builder.Register<AudioService>(Lifetime.Singleton);
			builder.Register<SaveSystem>(Lifetime.Singleton);
			builder.Register<SessionState>(Lifetime.Scoped);
			builder.Register<MatchTimer>(Lifetime.Scoped);
			Container container = builder.Build("Application");
			_root = AddNode(null, container, "Application", new[]
			{
				("AudioService", Lifetime.Singleton), ("SaveSystem", Lifetime.Singleton),
				("SessionState", Lifetime.Scoped), ("MatchTimer", Lifetime.Scoped),
			});
			_log.Write("Build  ·  Application", LogKind.Scope);

			Node session = AddSession();
			AddPlayer(session);
			Resolve(session);
		}

		private Node AddSession()
		{
			string name = $"Session {++_sessions}";
			Container container = _root.Container.CreateScope(builder =>
				builder.RegisterInstance(new ScopeLabel(name)).Override(), name);
			_log.Write($"CreateScope  ·  {name}", LogKind.Scope);
			return AddNode(_root, container, name, new[] { ("ScopeLabel", Lifetime.Singleton) });
		}

		private void AddPlayer(Node session)
		{
			string name = $"Player {++_players}";
			Container container = session.Container.CreateScope(builder =>
			{
				builder.RegisterInstance(new ScopeLabel(name)).Override();
				builder.Register<PlayerStats>(Lifetime.Scoped);
				builder.Register<PlayerInput>(Lifetime.Scoped);
			}, name);
			_log.Write($"CreateScope  ·  {name}", LogKind.Scope);
			Node player = AddNode(session, container, name, new[]
			{
				("ScopeLabel", Lifetime.Singleton), ("PlayerStats", Lifetime.Scoped), ("PlayerInput", Lifetime.Scoped),
			});
			Resolve(player);
		}

		private void Resolve(Node node)
		{
			try
			{
				if (node.Parent == _root)
				{
					node.Container.Resolve<SessionState>();
					node.Container.Resolve<MatchTimer>();
				}
				else if (node.Parent != null)
				{
					node.Container.Resolve<PlayerStats>();
					node.Container.Resolve<PlayerInput>();
				}
				else
				{
					node.Container.Resolve<AudioService>();
				}
				ShowcaseUI.Flash(node.Row);
			}
			catch (Exception exception)
			{
				_log.Write(exception.Message, LogKind.Info);
			}
		}

		private void CloseSessions()
		{
			foreach (Node session in _root.Children.ToArray())
			{
				Close(session);
			}
		}

		private void Close(Node node)
		{
			if (node == null || node.Container.IsDisposed)
			{
				return;
			}
			_log.Write($"Dispose scope  ·  {node.Name}", LogKind.Scope);
			node.Container.Dispose();
			Forget(node);
			node.Parent?.Children.Remove(node);
			ShowcaseUI.Leave(node.View);
		}

		private void Forget(Node node)
		{
			_nodes.Remove(node);
			foreach (Node child in node.Children)
			{
				Forget(child);
			}
		}

		private Node AddNode(Node parent, Container container, string name, (string Name, Lifetime Lifetime)[] services)
		{
			Node node = new Node(parent, container, name);
			_nodes.Add(node);
			parent?.Children.Add(node);

			node.View = ShowcaseUI.Box("tree-node", $"tree-node--depth{node.Depth}");
			node.Row = ShowcaseUI.Box("tree-row");
			node.Row.Add(ShowcaseUI.Box("tree-dot"));
			VisualElement names = ShowcaseUI.Box("tree-names");
			names.Add(ShowcaseUI.Text(name, "tree-name"));
			VisualElement pills = ShowcaseUI.Box("pills");
			foreach ((string service, Lifetime lifetime) in services)
			{
				Label pill = ShowcaseUI.Pill(lifetime);
				pill.text = service;
				pills.Add(pill);
			}
			names.Add(pills);
			node.Row.Add(names);

			VisualElement actions = ShowcaseUI.Box("tree-actions");
			if (node.Depth == 0)
			{
				actions.Add(ShowcaseUI.Button("+ Session", () => AddSession(), "btn--chip"));
			}
			else if (node.Depth == 1)
			{
				actions.Add(ShowcaseUI.Button("+ Player", () => AddPlayer(node), "btn--chip"));
			}
			actions.Add(ShowcaseUI.Button("Resolve", () => Resolve(node), "btn--chip"));
			if (node.Depth > 0)
			{
				actions.Add(ShowcaseUI.Button("Close", () => Close(node), "btn--chip", "btn--danger"));
			}
			node.Row.Add(actions);
			node.View.Add(node.Row);
			node.ChildrenView = ShowcaseUI.Box("tree-children");
			node.View.Add(node.ChildrenView);
			ShowcaseUI.Appear(parent?.ChildrenView ?? _tree, node.View);
			return node;
		}

		private sealed class Node
		{
			public Node(Node parent, Container container, string name)
			{
				Parent = parent;
				Container = container;
				Name = name;
				Depth = parent == null ? 0 : parent.Depth + 1;
			}

			public Node Parent { get; }
			public Container Container { get; }
			public string Name { get; }
			public int Depth { get; }
			public List<Node> Children { get; } = new();
			public VisualElement View { get; set; }
			public VisualElement Row { get; set; }
			public VisualElement ChildrenView { get; set; }
		}
	}
}
