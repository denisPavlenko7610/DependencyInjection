using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Editor
{
	[CustomEditor(typeof(LifetimeScope), true)]
	internal sealed class LifetimeScopeEditor : UnityEditor.Editor
	{
		private const int RefreshMilliseconds = 500;

		private VisualElement _panel;
		private Label _title;
		private Label _hint;
		private VisualElement _stats;
		private Button _open;
		private string _state;

		public override VisualElement CreateInspectorGUI()
		{
			VisualElement root = new VisualElement();
			DiagnosticsFormat.ApplyStyle(root, this);
			InspectorElement.FillDefaultInspector(root, serializedObject, this);

			_panel = new VisualElement();
			_panel.AddToClassList("rd-inspector");
			VisualElement header = new VisualElement();
			header.AddToClassList("rd-inspector__row");
			_title = new Label();
			_title.AddToClassList("rd-inspector__title");
			header.Add(_title);
			_panel.Add(header);
			_hint = new Label();
			_hint.AddToClassList("rd-inspector__hint");
			_panel.Add(_hint);
			_stats = new VisualElement();
			_stats.AddToClassList("rd-stats");
			_panel.Add(_stats);
			_open = new Button(Open) { text = "Open in DI Scopes" };
			_open.AddToClassList("rd-inspector__button");
			_panel.Add(_open);
			root.Add(_panel);

			UpdatePanel();
			root.schedule.Execute(UpdatePanel).Every(RefreshMilliseconds);
			return root;
		}

		private void UpdatePanel()
		{
			if (target is not LifetimeScope scope || _panel == null)
			{
				return;
			}
			Container container = scope.BuiltContainer;
			bool built = container != null && !container.IsDisposed;
			ScopeSnapshot snapshot = built ? container.Snapshot(null) : null;
			string state = built
				? $"{snapshot.Name}|{snapshot.Registrations.Count}|{snapshot.CachedCount}|{snapshot.OwnedResources}|{snapshot.Children.Count}"
				: scope.IsClosed ? "closed" : $"idle|{scope.AutoBuild}|{scope.SerializedParent}";
			if (state == _state)
			{
				return;
			}
			_state = state;

			_panel.EnableInClassList("rd-inspector--built", built);
			_panel.EnableInClassList("rd-inspector--closed", !built && scope.IsClosed);
			_stats.Clear();
			_open.SetEnabled(built);
			if (built)
			{
				_title.text = $"Built  ·  {snapshot.Name}";
				_hint.text = scope.SerializedParent != null ? $"Child of '{scope.SerializedParent.name}'."
					: !string.IsNullOrWhiteSpace(scope.SerializedParentType) ? $"Child of a loaded '{scope.SerializedParentType.Split(',')[0]}'."
					: "Composed by this LifetimeScope.";
				_stats.Add(DiagnosticsFormat.Stat(snapshot.Registrations.Count.ToString(), "registrations"));
				_stats.Add(DiagnosticsFormat.Stat(snapshot.CachedCount.ToString(), "cached"));
				_stats.Add(DiagnosticsFormat.Stat(snapshot.OwnedResources.ToString(), "owned"));
				_stats.Add(DiagnosticsFormat.Stat(snapshot.Children.Count.ToString(), "children"));
				return;
			}
			if (scope.IsClosed)
			{
				_title.text = "Closed";
				_hint.text = "The scope released its dependencies.";
				return;
			}
			_title.text = "Not built";
			_hint.text = EditorApplication.isPlaying
				? "Call Build() to compose this scope."
				: scope.AutoBuild
					? "Builds in Awake when Play Mode starts."
					: "Auto Build is off: call Build(parent) from your composition code.";
		}

		private void Open()
		{
			if (target is LifetimeScope scope && scope.BuiltContainer is { IsDisposed: false } container)
			{
				ScopeWindow.Reveal(container.DiagnosticsId);
			}
		}
	}
}
