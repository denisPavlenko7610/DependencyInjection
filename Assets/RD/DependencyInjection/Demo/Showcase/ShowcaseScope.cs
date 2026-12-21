using UnityEngine;

namespace RD.DependencyInjection.Demo
{
	/// <summary>
	/// Composition root of the showcase. The showcase is itself built with RD DI: every page is a Singleton contributed
	/// to one collection, and the UI controller receives that collection through method injection.
	/// Open Window → RD → Dependency Injection while it plays to inspect this graph live.
	/// </summary>
	public sealed class ShowcaseScope : LifetimeScope
	{
		[SerializeField] private ShowcaseController _controller;

		protected override void Configure(ContainerBuilder builder)
		{
			builder.Register<OverviewPage>(Lifetime.Singleton).As<ShowcasePage>().IntoCollection();
			builder.Register<QuickStartPage>(Lifetime.Singleton).As<ShowcasePage>().IntoCollection();
			builder.Register<ComparisonPage>(Lifetime.Singleton).As<ShowcasePage>().IntoCollection();
			builder.Register<ScopeTreePage>(Lifetime.Singleton).As<ShowcasePage>().IntoCollection();
			builder.Register<DiagnosticsPage>(Lifetime.Singleton).As<ShowcasePage>().IntoCollection();
			builder.Register<PerformancePage>(Lifetime.Singleton).As<ShowcasePage>().IntoCollection();
			builder.RegisterComponent(_controller != null ? _controller : GetComponent<ShowcaseController>());
		}
	}
}
