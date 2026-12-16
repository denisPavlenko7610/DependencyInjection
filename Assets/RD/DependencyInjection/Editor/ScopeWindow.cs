using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Editor
{
	internal sealed class ScopeWindow : EditorWindow
	{
		private const string MenuPath = "Window/RD/Dependency Injection";
		private const string WindowTitle = "DI Scopes";
		private const int AutoRefreshMilliseconds = 500;
		private const int FlashMilliseconds = 1400;

		[SerializeField] private bool _autoRefresh = true;
		[SerializeField] private int _selectedId;
		[SerializeField] private string _search = string.Empty;
		[SerializeField] private bool _showSingleton = true;
		[SerializeField] private bool _showScoped = true;
		[SerializeField] private bool _showTransient = true;

		private readonly HashSet<string> _expanded = new();
		private readonly Dictionary<int, ScopeSnapshot> _scopes = new();
		private List<ScopeSnapshot> _roots = new();
		private string _fingerprint;

		private TreeView _tree;
		private ScrollView _details;
		private VisualElement _content;
		private VisualElement _empty;
		private Label _status;
		private Label _scopesHeader;

		[MenuItem(MenuPath)]
		private static void Open() => GetWindow<ScopeWindow>(WindowTitle);

		internal static void Reveal(int scopeId)
		{
			ScopeWindow window = GetWindow<ScopeWindow>(WindowTitle);
			window.Refresh(true);
			window.Navigate(scopeId, null);
		}

		/// <summary>Selects a scope by name and expands one of its registrations. Used by media capture tooling.</summary>
		internal bool RevealByName(string scopeName, string implementationName)
		{
			Refresh(true);
			ScopeSnapshot scope = _scopes.Values.FirstOrDefault(candidate => candidate.Name == scopeName);
			if (scope == null)
			{
				return false;
			}
			int index = implementationName == null
				? -1
				: scope.Registrations.FindIndex(registration => registration.Implementation.Name == implementationName);
			Navigate(scope.Id, index >= 0 ? RowKey(scope, index) : null);
			return true;
		}

		private void OnEnable() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

		private void OnDisable() => EditorApplication.playModeStateChanged -= OnPlayModeChanged;

		private void OnPlayModeChanged(PlayModeStateChange change) =>
			rootVisualElement.schedule.Execute(() => Refresh(true));

		private void CreateGUI()
		{
			VisualElement root = rootVisualElement;
			DiagnosticsFormat.ApplyStyle(root, this);

			root.Add(CreateToolbar());

			_content = new VisualElement();
			_content.AddToClassList("rd-content");
			TwoPaneSplitView split = new TwoPaneSplitView(0, 240, TwoPaneSplitViewOrientation.Horizontal);
			split.Add(CreateScopePane());
			_details = new ScrollView(ScrollViewMode.Vertical);
			_details.AddToClassList("rd-details");
			split.Add(_details);
			_content.Add(split);
			root.Add(_content);

			_empty = CreateEmptyState();
			root.Add(_empty);

			_status = new Label();
			_status.AddToClassList("rd-status");
			root.Add(_status);

			root.schedule.Execute(() =>
			{
				if (_autoRefresh && EditorApplication.isPlaying)
				{
					Refresh(false);
				}
			}).Every(AutoRefreshMilliseconds);

			Refresh(true);
		}

		private Toolbar CreateToolbar()
		{
			Toolbar toolbar = new Toolbar();
			toolbar.AddToClassList("rd-toolbar");
			toolbar.Add(new ToolbarButton(() => Refresh(true)) { text = "Refresh", tooltip = "Capture a new snapshot" });

			ToolbarToggle auto = new ToolbarToggle
			{
				text = "Auto",
				value = _autoRefresh,
				tooltip = "Refresh automatically in Play Mode when the scope graph changes",
			};
			auto.RegisterValueChangedCallback(change => _autoRefresh = change.newValue);
			toolbar.Add(auto);
			toolbar.Add(new ToolbarSpacer { flex = true });

			toolbar.Add(LifetimeToggle("Singleton", "rd-filter--singleton", _showSingleton, value => _showSingleton = value));
			toolbar.Add(LifetimeToggle("Scoped", "rd-filter--scoped", _showScoped, value => _showScoped = value));
			toolbar.Add(LifetimeToggle("Transient", "rd-filter--transient", _showTransient, value => _showTransient = value));

			ToolbarSearchField search = new ToolbarSearchField { value = _search };
			search.AddToClassList("rd-search");
			search.RegisterValueChangedCallback(change =>
			{
				_search = change.newValue ?? string.Empty;
				RebuildView();
			});
			toolbar.Add(search);
			return toolbar;
		}

		private ToolbarToggle LifetimeToggle(string text, string modifier, bool value, Action<bool> assign)
		{
			ToolbarToggle toggle = new ToolbarToggle { text = text, value = value, tooltip = $"Show {text} registrations" };
			toggle.AddToClassList("rd-filter");
			toggle.AddToClassList(modifier);
			toggle.RegisterValueChangedCallback(change =>
			{
				assign(change.newValue);
				RebuildView();
			});
			return toggle;
		}

		private VisualElement CreateScopePane()
		{
			VisualElement pane = new VisualElement();
			pane.AddToClassList("rd-scopes");
			_scopesHeader = new Label("SCOPES");
			_scopesHeader.AddToClassList("rd-section-title");
			pane.Add(_scopesHeader);

			_tree = new TreeView
			{
				fixedItemHeight = 24,
				selectionType = SelectionType.Single,
				makeItem = MakeScopeItem,
			};
			_tree.AddToClassList("rd-tree");
			_tree.bindItem = (element, index) => BindScopeItem(element, _tree.GetItemDataForIndex<ScopeSnapshot>(index));
			_tree.selectionChanged += selection =>
			{
				foreach (object item in selection)
				{
					if (item is ScopeSnapshot scope && scope.Id != _selectedId)
					{
						_selectedId = scope.Id;
						ShowDetails(false);
					}
				}
			};
			pane.Add(_tree);
			return pane;
		}

		private static VisualElement MakeScopeItem()
		{
			VisualElement row = new VisualElement();
			row.AddToClassList("rd-scope-item");
			VisualElement icon = new VisualElement { name = "icon" };
			icon.AddToClassList("rd-scope-item__icon");
			row.Add(icon);
			Label name = new Label { name = "name" };
			name.AddToClassList("rd-scope-item__name");
			row.Add(name);
			Label count = new Label { name = "count" };
			count.AddToClassList("rd-scope-item__count");
			row.Add(count);
			return row;
		}

		private void BindScopeItem(VisualElement element, ScopeSnapshot scope)
		{
			element.Q<Label>("name").text = scope.Name;
			bool unity = scope.Owner != null;
			VisualElement icon = element.Q("icon");
			icon.EnableInClassList("rd-scope-item__icon--unity", unity);
			icon.tooltip = unity ? $"LifetimeScope on '{scope.Owner.name}'" : "Pure C# container";

			int visible = scope.Registrations.Count(Matches);
			Label count = element.Q<Label>("count");
			count.text = visible.ToString();
			count.tooltip = $"{visible} of {scope.Registrations.Count} registrations shown";
			element.EnableInClassList("rd-scope-item--dimmed", IsFiltering && visible == 0);
		}

		private VisualElement CreateEmptyState()
		{
			VisualElement empty = new VisualElement();
			empty.AddToClassList("rd-empty");
			VisualElement glyph = new VisualElement();
			glyph.AddToClassList("rd-empty__glyph");
			empty.Add(glyph);
			Label title = new Label("No active scopes");
			title.AddToClassList("rd-empty__title");
			empty.Add(title);
			Label text = new Label("Enter Play Mode or build a Container to inspect its scopes, registrations and cached instances.");
			text.AddToClassList("rd-empty__text");
			empty.Add(text);
			Button play = new Button(EditorApplication.EnterPlaymode) { text = "Enter Play Mode" };
			play.AddToClassList("rd-empty__button");
			empty.Add(play);
			return empty;
		}

		private void Refresh(bool force)
		{
			if (_tree == null)
			{
				return;
			}
			List<ScopeSnapshot> roots = Container.CaptureSnapshots();
			string fingerprint = Fingerprint(roots);
			if (!force && fingerprint == _fingerprint)
			{
				return;
			}
			_fingerprint = fingerprint;
			_roots = roots;
			_scopes.Clear();
			foreach (ScopeSnapshot root in _roots)
			{
				Index(root);
			}
			if (!_scopes.ContainsKey(_selectedId))
			{
				_selectedId = _roots.Count != 0 ? _roots[0].Id : 0;
			}
			RebuildView(true);
		}

		private void Index(ScopeSnapshot scope)
		{
			_scopes[scope.Id] = scope;
			foreach (ScopeSnapshot child in scope.Children)
			{
				Index(child);
			}
		}

		private void RebuildView(bool keepScroll = false)
		{
			if (_tree == null)
			{
				return;
			}
			bool empty = _roots.Count == 0;
			_empty.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
			_content.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;

			_tree.SetRootItems(_roots.Select(ToItem).ToList());
			_tree.Rebuild();
			_tree.ExpandAll();
			if (_scopes.ContainsKey(_selectedId))
			{
				_tree.SetSelectionByIdWithoutNotify(new[] { _selectedId });
			}
			_scopesHeader.text = $"SCOPES  {_scopes.Count}";
			ShowDetails(keepScroll);
			UpdateStatus();
		}

		private static TreeViewItemData<ScopeSnapshot> ToItem(ScopeSnapshot scope) =>
			new(scope.Id, scope, scope.Children.Select(ToItem).ToList());

		private void UpdateStatus()
		{
			int registrations = _scopes.Values.Sum(scope => scope.Registrations.Count);
			int cached = _scopes.Values.Sum(scope => scope.CachedCount);
			_status.text = _roots.Count == 0
				? $"No scopes  ·  {DateTime.Now:HH:mm:ss}"
				: $"{_scopes.Count} scopes  ·  {registrations} registrations  ·  {cached} cached instances  ·  {DateTime.Now:HH:mm:ss}";
		}

		private void ShowDetails(bool keepScroll)
		{
			Vector2 offset = _details.scrollOffset;
			_details.Clear();
			if (!_scopes.TryGetValue(_selectedId, out ScopeSnapshot scope))
			{
				return;
			}

			_details.Add(CreateHeader(scope));

			List<(RegistrationSnapshot Registration, int Index)> visible = scope.Registrations
				.Select((registration, index) => (registration, index))
				.Where(entry => Matches(entry.registration))
				.ToList();
			_details.Add(SectionTitle(IsFiltering
				? $"REGISTRATIONS  {visible.Count} / {scope.Registrations.Count}"
				: $"REGISTRATIONS  {scope.Registrations.Count}"));
			if (visible.Count == 0)
			{
				_details.Add(Muted(scope.Registrations.Count == 0 ? "This scope declares no registrations." : "No registrations match the current filter."));
			}
			foreach ((RegistrationSnapshot registration, int index) in visible)
			{
				_details.Add(CreateRegistrationRow(scope, registration, RowKey(scope, index)));
			}

			List<InstanceSnapshot> inherited = scope.InheritedInstances.Where(instance => MatchesText(instance.Registration)).ToList();
			if (inherited.Count != 0)
			{
				_details.Add(SectionTitle($"SCOPED INSTANCES FROM ANCESTOR DEFINITIONS  {inherited.Count}"));
				foreach (InstanceSnapshot instance in inherited)
				{
					_details.Add(CreateInstanceLine(instance, true));
				}
			}

			if (scope.Children.Count != 0)
			{
				_details.Add(SectionTitle($"CHILD SCOPES  {scope.Children.Count}"));
				VisualElement chips = new VisualElement();
				chips.AddToClassList("rd-chips");
				foreach (ScopeSnapshot child in scope.Children)
				{
					Button chip = new Button(() => Navigate(child.Id, null)) { text = child.Name, tooltip = child.Path };
					chip.AddToClassList("rd-link-chip");
					chips.Add(chip);
				}
				_details.Add(chips);
			}

			if (keepScroll)
			{
				_details.schedule.Execute(() => _details.scrollOffset = offset);
			}
		}

		private VisualElement CreateHeader(ScopeSnapshot scope)
		{
			VisualElement header = new VisualElement();
			header.AddToClassList("rd-header");

			VisualElement titleRow = new VisualElement();
			titleRow.AddToClassList("rd-header__row");
			Label title = new Label(scope.Name);
			title.AddToClassList("rd-header__title");
			titleRow.Add(title);
			titleRow.Add(DiagnosticsFormat.Badge(scope.Parent == null ? "Root" : $"Depth {scope.Depth}", "rd-badge--neutral"));
			header.Add(titleRow);

			VisualElement breadcrumbs = new VisualElement();
			breadcrumbs.AddToClassList("rd-breadcrumbs");
			List<ScopeSnapshot> path = new List<ScopeSnapshot>();
			for (ScopeSnapshot level = scope; level != null; level = level.Parent)
			{
				path.Insert(0, level);
			}
			for (int index = 0; index < path.Count; index++)
			{
				ScopeSnapshot level = path[index];
				if (index != 0)
				{
					Label separator = new Label("›");
					separator.AddToClassList("rd-breadcrumbs__separator");
					breadcrumbs.Add(separator);
				}
				Button crumb = new Button(() => Navigate(level.Id, null)) { text = level.Name };
				crumb.AddToClassList("rd-breadcrumbs__item");
				crumb.SetEnabled(level != scope);
				breadcrumbs.Add(crumb);
			}
			header.Add(breadcrumbs);

			VisualElement owner = new VisualElement();
			owner.AddToClassList("rd-header__owner");
			if (scope.Owner != null)
			{
				UnityEngine.Object target = scope.Owner;
				Button ping = new Button(() =>
				{
					EditorGUIUtility.PingObject(target);
					Selection.activeObject = target;
				})
				{
					text = $"{target.name}  ·  {DiagnosticsFormat.TypeName(target.GetType())}",
					tooltip = "Select the owning LifetimeScope",
				};
				ping.AddToClassList("rd-object-link");
				owner.Add(ping);
			}
			else
			{
				owner.Add(Muted("Pure C# container"));
			}
			header.Add(owner);

			VisualElement stats = new VisualElement();
			stats.AddToClassList("rd-stats");
			stats.Add(DiagnosticsFormat.Stat(scope.Registrations.Count.ToString(), "registrations"));
			stats.Add(DiagnosticsFormat.Stat(scope.CachedCount.ToString(), "cached"));
			stats.Add(DiagnosticsFormat.Stat(scope.OwnedResources.ToString(), "owned disposables"));
			stats.Add(DiagnosticsFormat.Stat(scope.Children.Count.ToString(), "child scopes"));
			header.Add(stats);
			return header;
		}

		private VisualElement CreateRegistrationRow(ScopeSnapshot scope, RegistrationSnapshot registration, string key)
		{
			bool expanded = _expanded.Contains(key);
			VisualElement row = new VisualElement { userData = key };
			row.AddToClassList("rd-row");
			row.EnableInClassList("rd-row--expanded", expanded);

			VisualElement header = new VisualElement();
			header.AddToClassList("rd-row__header");
			Label arrow = new Label(expanded ? "▾" : "▸");
			arrow.AddToClassList("rd-row__arrow");
			header.Add(arrow);
			header.Add(DiagnosticsFormat.Badge(registration.Lifetime.ToString(), DiagnosticsFormat.LifetimeClass(registration.Lifetime)));

			string services = registration.Services.Length == 0
				? DiagnosticsFormat.TypeName(registration.Implementation)
				: string.Join(", ", registration.Services.Select(DiagnosticsFormat.TypeName));
			Label service = new Label(services) { tooltip = string.Join("\n", registration.Services.Select(type => type.FullName)) };
			service.AddToClassList("rd-row__service");
			header.Add(service);
			if (registration.Services.Length != 1 || registration.Services[0] != registration.Implementation)
			{
				Label implementation = new Label($"→  {DiagnosticsFormat.TypeName(registration.Implementation)}")
				{
					tooltip = registration.Implementation.FullName,
				};
				implementation.AddToClassList("rd-row__implementation");
				header.Add(implementation);
			}

			VisualElement spacer = new VisualElement();
			spacer.AddToClassList("rd-flex");
			header.Add(spacer);
			foreach (Label chip in Chips(registration))
			{
				header.Add(chip);
			}
			header.Add(StateDot(registration));
			header.RegisterCallback<ClickEvent>(_ =>
			{
				if (!_expanded.Remove(key))
				{
					_expanded.Add(key);
				}
				ShowDetails(true);
			});
			row.Add(header);

			if (expanded)
			{
				row.Add(CreateRegistrationBody(scope, registration));
			}
			return row;
		}

		private static IEnumerable<Label> Chips(RegistrationSnapshot registration)
		{
			if (registration.Key != null)
			{
				yield return DiagnosticsFormat.Badge($"key {DiagnosticsFormat.Key(registration.Key)}", "rd-badge--key", "Keyed registration");
			}
			string source = DiagnosticsFormat.SourceLabel(registration.Source);
			if (source != null)
			{
				yield return DiagnosticsFormat.Badge(source, "rd-badge--neutral");
			}
			if (registration.OpenGeneric)
			{
				yield return DiagnosticsFormat.Badge("Open generic", "rd-badge--neutral");
			}
			if (registration.EntryPoint)
			{
				yield return DiagnosticsFormat.Badge("Entry point", "rd-badge--entry", "Receives lifecycle callbacks");
			}
			if (registration.Collection)
			{
				yield return DiagnosticsFormat.Badge("Collection", "rd-badge--neutral", "Contributes to IEnumerable / IReadOnlyList / array");
			}
			if (registration.Override)
			{
				yield return DiagnosticsFormat.Badge("Override", "rd-badge--warning", "Shadows ancestor registrations");
			}
			if (registration.Eager && !registration.EntryPoint)
			{
				yield return DiagnosticsFormat.Badge("Non-lazy", "rd-badge--neutral", "Created during Build");
			}
		}

		private static Label StateDot(RegistrationSnapshot registration)
		{
			Label dot = new Label();
			dot.AddToClassList("rd-state");
			if (registration.Lifetime == Lifetime.Transient)
			{
				dot.AddToClassList("rd-state--transient");
				dot.tooltip = "Transient: a new instance per request, never cached";
			}
			else if (registration.Instances.Any(instance => instance.Destroyed))
			{
				dot.AddToClassList("rd-state--destroyed");
				dot.tooltip = "Cached Unity object was destroyed";
			}
			else if (registration.Instances.Count != 0)
			{
				dot.AddToClassList("rd-state--cached");
				dot.tooltip = registration.Instances.Count == 1 ? "Instance created and cached" : $"{registration.Instances.Count} closed instances cached";
			}
			else
			{
				dot.AddToClassList("rd-state--lazy");
				dot.tooltip = "Not created yet in this scope";
			}
			return dot;
		}

		private VisualElement CreateRegistrationBody(ScopeSnapshot scope, RegistrationSnapshot registration)
		{
			VisualElement body = new VisualElement();
			body.AddToClassList("rd-row__body");
			body.Add(Field("Implementation", registration.Implementation.FullName));
			if (registration.Services.Length > 1)
			{
				body.Add(Field("Exposed as", string.Join(", ", registration.Services.Select(DiagnosticsFormat.TypeName))));
			}

			if (registration.Source is RegistrationSource.Factory or RegistrationSource.UnityFactory && registration.Dependencies.Length == 0)
			{
				body.Add(Field("Dependencies", "Resolved inside the factory"));
			}
			else if (registration.Dependencies.Length == 0)
			{
				body.Add(Field("Dependencies", "None"));
			}
			else
			{
				Label label = new Label("Dependencies");
				label.AddToClassList("rd-field__label");
				body.Add(label);
				foreach ((Type type, object key) in registration.Dependencies)
				{
					body.Add(CreateDependencyLine(scope, type, key));
				}
			}

			if (registration.Instances.Count != 0)
			{
				Label label = new Label("Cached in this scope");
				label.AddToClassList("rd-field__label");
				body.Add(label);
				foreach (InstanceSnapshot instance in registration.Instances)
				{
					body.Add(CreateInstanceLine(instance, false));
				}
			}
			else if (registration.Lifetime == Lifetime.Scoped && scope.Children.Count != 0)
			{
				body.Add(Field("Instances", "Scoped: each requesting child scope builds its own"));
			}
			return body;
		}

		private VisualElement CreateDependencyLine(ScopeSnapshot scope, Type type, object key)
		{
			VisualElement line = new VisualElement();
			line.AddToClassList("rd-dependency");
			string name = DiagnosticsFormat.TypeName(type) + (key != null ? $"  [key {DiagnosticsFormat.Key(key)}]" : string.Empty);
			(ScopeSnapshot Scope, int Index, bool Collection)? provider = FindProvider(scope, type, key);
			if (provider is { } found)
			{
				RegistrationSnapshot target = found.Scope.Registrations[found.Index];
				Button link = new Button(() => Navigate(found.Scope.Id, RowKey(found.Scope, found.Index)))
				{
					text = name,
					tooltip = $"Go to {DiagnosticsFormat.TypeName(target.Implementation)} in '{found.Scope.Name}'",
				};
				link.AddToClassList("rd-dependency__link");
				line.Add(link);
				line.Add(DiagnosticsFormat.Badge(target.Lifetime.ToString(), DiagnosticsFormat.LifetimeClass(target.Lifetime)));
				Label from = new Label(found.Scope == scope ? "this scope" : $"from {found.Scope.Name}");
				from.AddToClassList("rd-dependency__from");
				line.Add(from);
				if (found.Collection)
				{
					line.Add(DiagnosticsFormat.Badge("collection", "rd-badge--neutral"));
				}
			}
			else
			{
				Label label = new Label(name);
				label.AddToClassList("rd-dependency__name");
				line.Add(label);
				Label from = new Label(type == typeof(IObjectResolver) ? "provided by the container" : "synthetic or empty collection");
				from.AddToClassList("rd-dependency__from");
				line.Add(from);
			}
			return line;
		}

		private static (ScopeSnapshot Scope, int Index, bool Collection)? FindProvider(ScopeSnapshot scope, Type type, object key)
		{
			(ScopeSnapshot, int)? direct = Find(scope, type, key);
			if (direct is { } exact)
			{
				return (exact.Item1, exact.Item2, false);
			}
			Type element = type.IsArray ? type.GetElementType()
				: type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(IEnumerable<>)
					|| type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)) ? type.GetGenericArguments()[0]
				: null;
			if (element != null && Find(scope, element, key) is { } collection)
			{
				return (collection.Item1, collection.Item2, true);
			}
			return null;
		}

		private static (ScopeSnapshot, int)? Find(ScopeSnapshot scope, Type type, object key)
		{
			for (ScopeSnapshot level = scope; level != null; level = level.Parent)
			{
				for (int index = 0; index < level.Registrations.Count; index++)
				{
					if (level.Registrations[index].Exposes(type, key))
					{
						return (level, index);
					}
				}
			}
			return null;
		}

		private static VisualElement CreateInstanceLine(InstanceSnapshot instance, bool showRegistration)
		{
			VisualElement line = new VisualElement();
			line.AddToClassList("rd-instance");
			Label dot = new Label();
			dot.AddToClassList("rd-state");
			dot.AddToClassList(instance.Destroyed ? "rd-state--destroyed" : "rd-state--cached");
			line.Add(dot);
			string text = DiagnosticsFormat.TypeName(instance.RuntimeType);
			if (showRegistration && instance.Registration != instance.RuntimeType)
			{
				text = $"{DiagnosticsFormat.TypeName(instance.Registration)}  →  {text}";
			}
			if (instance.UnityObject != null)
			{
				UnityEngine.Object target = instance.UnityObject;
				Button link = new Button(() =>
				{
					EditorGUIUtility.PingObject(target);
					Selection.activeObject = target;
				})
				{
					text = $"{text}  ·  {target.name}",
				};
				link.AddToClassList("rd-object-link");
				line.Add(link);
			}
			else
			{
				Label label = new Label(instance.Destroyed ? $"{text}  (destroyed)" : text);
				label.EnableInClassList("rd-instance--destroyed", instance.Destroyed);
				line.Add(label);
			}
			return line;
		}

		private void Navigate(int scopeId, string rowKey)
		{
			if (!_scopes.ContainsKey(scopeId))
			{
				return;
			}
			if (rowKey != null)
			{
				_expanded.Add(rowKey);
			}
			_selectedId = scopeId;
			_tree.SetSelectionByIdWithoutNotify(new[] { scopeId });
			_tree.ScrollToItemById(scopeId);
			ShowDetails(false);
			if (rowKey == null)
			{
				return;
			}
			_details.schedule.Execute(() =>
			{
				VisualElement row = _details.Query(className: "rd-row").Where(element => Equals(element.userData, rowKey)).First();
				if (row == null)
				{
					return;
				}
				_details.ScrollTo(row);
				row.AddToClassList("rd-row--flash");
				row.schedule.Execute(() => row.RemoveFromClassList("rd-row--flash")).ExecuteLater(FlashMilliseconds);
			});
		}

		private bool IsFiltering => !string.IsNullOrWhiteSpace(_search) || !_showSingleton || !_showScoped || !_showTransient;

		private bool Matches(RegistrationSnapshot registration)
		{
			bool lifetime = registration.Lifetime switch
			{
				Lifetime.Singleton => _showSingleton,
				Lifetime.Scoped => _showScoped,
				_ => _showTransient,
			};
			if (!lifetime)
			{
				return false;
			}
			if (string.IsNullOrWhiteSpace(_search))
			{
				return true;
			}
			return MatchesText(registration.Implementation)
				|| registration.Services.Any(MatchesText)
				|| registration.Key != null && Contains(registration.Key.ToString());
		}

		private bool MatchesText(Type type) =>
			string.IsNullOrWhiteSpace(_search) || type != null && Contains(DiagnosticsFormat.TypeName(type));

		private bool Contains(string text) => text.IndexOf(_search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;

		private static string RowKey(ScopeSnapshot scope, int index) => $"{scope.Id}:{index}";

		private static string Fingerprint(List<ScopeSnapshot> roots)
		{
			System.Text.StringBuilder builder = new System.Text.StringBuilder();
			void Append(ScopeSnapshot scope)
			{
				builder.Append(scope.Id).Append(':').Append(scope.Registrations.Count).Append(':')
					.Append(scope.CachedCount).Append(':').Append(scope.OwnedResources).Append(':')
					.Append(scope.Registrations.Sum(registration => registration.Instances.Count(instance => instance.Destroyed)))
					.Append('(');
				foreach (ScopeSnapshot child in scope.Children)
				{
					Append(child);
				}
				builder.Append(')');
			}
			foreach (ScopeSnapshot root in roots)
			{
				Append(root);
			}
			return builder.ToString();
		}

		private static Label SectionTitle(string text)
		{
			Label label = new Label(text);
			label.AddToClassList("rd-section-title");
			return label;
		}

		private static Label Muted(string text)
		{
			Label label = new Label(text);
			label.AddToClassList("rd-muted");
			return label;
		}

		private static VisualElement Field(string name, string value)
		{
			VisualElement field = new VisualElement();
			field.AddToClassList("rd-field");
			Label label = new Label(name);
			label.AddToClassList("rd-field__label");
			field.Add(label);
			Label text = new Label(value);
			text.AddToClassList("rd-field__value");
			field.Add(text);
			return field;
		}
	}
}
