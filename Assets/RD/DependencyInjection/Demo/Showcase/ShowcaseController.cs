using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Demo
{
	/// <summary>
	/// Builds the tabbed UI Toolkit shell of the showcase. Pages arrive through method injection from
	/// <see cref="ShowcaseScope"/>; the controller only lays them out and runs the optional auto tour.
	/// </summary>
	[RequireComponent(typeof(UIDocument))]
	public sealed class ShowcaseController : MonoBehaviour
	{
		[SerializeField] private UIDocument _document;
		[SerializeField] private StyleSheet _styleSheet;
		[SerializeField] private bool _autoTour;
		[SerializeField, Min(3f)] private float _tourInterval = 9f;

		private readonly List<Button> _navButtons = new();
		private IReadOnlyList<ShowcasePage> _pages = Array.Empty<ShowcasePage>();
		private VisualElement _boundRoot;
		private VisualElement _content;
		private Label _title;
		private Label _subtitle;
		private Label _snippet;
		private Label _footer;
		private Texture2D _sidebarTexture;
		private int _current = -1;
		private float _nextTour;
		private float _nextFooter;
		private float _smoothedDelta = 1f / 60f;

		/// <summary>Number of tabs, available once the UI is bound.</summary>
		public int PageCount => _boundRoot == null ? 0 : _pages.Count;

		[Inject]
		internal void Construct(IReadOnlyList<ShowcasePage> pages) => _pages = pages;

		private void Awake() => _document ??= GetComponent<UIDocument>();

		private void Update()
		{
			VisualElement root = _document != null && _document.isActiveAndEnabled ? _document.rootVisualElement : null;
			if (root?.panel == null || _pages.Count == 0)
			{
				Release();
				return;
			}
			if (!ReferenceEquals(root, _boundRoot))
			{
				Release();
				try
				{
					Bind(root);
				}
				catch (Exception exception)
				{
					enabled = false;
					Debug.LogException(exception, this);
					return;
				}
			}

			_smoothedDelta = Mathf.Lerp(_smoothedDelta, Time.unscaledDeltaTime, 0.05f);
			if (_current >= 0)
			{
				_pages[_current].Tick();
			}
			if (_autoTour && Time.unscaledTime >= _nextTour)
			{
				Show((_current + 1) % _pages.Count);
			}
			if (Time.unscaledTime >= _nextFooter)
			{
				_nextFooter = Time.unscaledTime + 0.5f;
				int scopes = 0;
				foreach (ShowcasePage page in _pages)
				{
					scopes += page.LiveScopes;
				}
				_footer.text = $"{scopes} live demo scopes\n{1f / _smoothedDelta:0} FPS";
			}
		}

		private void OnDisable() => Release();

		private void OnDestroy()
		{
			Release();
			if (_sidebarTexture != null)
			{
				Destroy(_sidebarTexture);
			}
		}

		/// <summary>Switches to the tab at <paramref name="index"/>.</summary>
		public void ShowPage(int index)
		{
			if (index < 0 || index >= PageCount)
			{
				throw new ArgumentOutOfRangeException(nameof(index));
			}
			Show(index);
		}

		private void Bind(VisualElement root)
		{
			_boundRoot = root;
			if (_styleSheet != null)
			{
				root.styleSheets.Add(_styleSheet);
			}
			else
			{
				Debug.LogWarning("ShowcaseController has no style sheet assigned; the showcase will look unstyled.", this);
			}

			VisualElement app = ShowcaseUI.Box("app");
			app.Add(BuildSidebar());
			VisualElement main = ShowcaseUI.Box("main");
			VisualElement header = ShowcaseUI.Box("header");
			_title = ShowcaseUI.Text(string.Empty, "page-title");
			_subtitle = ShowcaseUI.Text(string.Empty, "page-subtitle");
			_snippet = ShowcaseUI.Text(string.Empty, "snippet");
			header.Add(_title);
			header.Add(_subtitle);
			header.Add(_snippet);
			main.Add(header);
			_content = ShowcaseUI.Box("content");
			main.Add(_content);
			app.Add(main);
			root.Add(app);

			foreach (ShowcasePage page in _pages)
			{
				page.Build();
				page.Root.style.display = DisplayStyle.None;
				_content.Add(page.Root);
			}
			Show(0);
		}

		private VisualElement BuildSidebar()
		{
			VisualElement sidebar = ShowcaseUI.Box("sidebar");
			if (_sidebarTexture == null)
			{
				_sidebarTexture = ShowcaseUI.Gradient(
					new Color(0.62f, 0.27f, 0.17f),
					new Color(0.3f, 0.12f, 0.36f),
					new Color(0.42f, 0.15f, 0.45f));
			}
			sidebar.style.backgroundImage = new StyleBackground(_sidebarTexture);

			VisualElement brand = ShowcaseUI.Box("brand");
			brand.Add(ShowcaseUI.Text("DI", "brand-badge"));
			VisualElement names = ShowcaseUI.Box("brand-names");
			names.Add(ShowcaseUI.Text("RD DI", "brand-title"));
			names.Add(ShowcaseUI.Text("Dependency injection\nfor Unity 6", "brand-version"));
			brand.Add(names);
			sidebar.Add(brand);

			VisualElement nav = ShowcaseUI.Box("nav");
			for (int index = 0; index < _pages.Count; index++)
			{
				int page = index;
				Button button = ShowcaseUI.Button($"{index + 1:00}   {_pages[index].Title}", () => Show(page), "nav-item");
				_navButtons.Add(button);
				nav.Add(button);
			}
			sidebar.Add(nav);

			VisualElement footer = ShowcaseUI.Box("sidebar-footer");
			Toggle tour = new Toggle("Auto tour") { value = _autoTour };
			tour.AddToClassList("toggle");
			tour.RegisterValueChangedCallback(change =>
			{
				_autoTour = change.newValue;
				_nextTour = Time.unscaledTime + _tourInterval;
			});
			footer.Add(tour);
			_footer = ShowcaseUI.Text(string.Empty, "footer-stats");
			footer.Add(_footer);
			sidebar.Add(footer);
			return sidebar;
		}

		private void Show(int index)
		{
			if (_current == index)
			{
				return;
			}
			if (_current >= 0)
			{
				ShowcasePage previous = _pages[_current];
				previous.Exit();
				previous.Root.style.display = DisplayStyle.None;
				_navButtons[_current].RemoveFromClassList("nav-item--active");
			}

			_current = index;
			ShowcasePage page = _pages[index];
			page.Root.style.display = DisplayStyle.Flex;
			page.Root.AddToClassList("page--enter");
			page.Root.schedule.Execute(() => page.Root.RemoveFromClassList("page--enter")).ExecuteLater(16);
			_navButtons[index].AddToClassList("nav-item--active");
			_title.text = page.Title;
			_subtitle.text = page.Subtitle;
			_snippet.text = page.Snippet;
			_nextTour = Time.unscaledTime + _tourInterval;
			page.Enter();
		}

		private void Release()
		{
			if (_boundRoot == null)
			{
				return;
			}
			if (_current >= 0)
			{
				_pages[_current].Exit();
			}
			_navButtons.Clear();
			_boundRoot.Clear();
			if (_styleSheet != null)
			{
				_boundRoot.styleSheets.Remove(_styleSheet);
			}
			_boundRoot = null;
			_current = -1;
		}
	}
}
