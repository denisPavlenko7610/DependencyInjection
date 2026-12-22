# Asset Store listing: RD DI

- **Title:** RD DI
- **Extended title:** RD Scope – Dependency Injection
- **Publisher:** RD
- **Price:** Free
- **Category:** Tools / Utilities
- **Version:** 1.0.2
- **Minimum Unity:** 6000.0 (verified on 6000.0.85f2)
- **Render pipeline:** independent
- **Tags:** dependency injection, di, ioc, container, scope, lifetime, architecture

## Short description

Scoped dependency injection for Unity 6 that catches wiring mistakes when a scope is built, with a live scope inspector.

## Key features

- Singleton, scoped and transient lifetimes with parent and child scopes for sessions, levels and players.
- Constructor and method injection, keyed registrations, collections, open generics and factories with arguments.
- Unity integration: `LifetimeScope` for scenes and prefabs, automatic injection of the scope hierarchy, parents from
  other scenes and an optional project-wide scope.
- Plain C# entry points (Initialize, Start, async start, Tick, Dispose).
- `IObjectResolver` injection for spawners, `WithParameter` values and build callbacks.
- Fails fast: missing services, cycles, captive lifetimes and accidental shadowing are rejected at build time,
  with the full dependency path in every error.
- Honest ownership: a scope disposes only what it created, children first, in reverse order.
- Live editor tools: the DI Scopes window, a LifetimeScope inspector and the DI Portal welcome window.
- Interactive showcase: quick start, feature comparison, live scope tree, diagnostics and a live benchmark.
- Full C# source, no dependencies, IL2CPP ready (`link.xml` sample), 51 Edit Mode and 11 Play Mode tests.

## Technical details

- Assemblies: `RD.DependencyInjection`, `RD.DependencyInjection.Editor`.
- Demo scene: `Assets/RD/DependencyInjection/Demo/DependencyInjectionExample.unity` (UI Toolkit showcase).
- Documentation: `Assets/RD/DependencyInjection/README.md`.
- Dependencies: none beyond built-in modules.

## Release notes (1.0.2)

- Inject `IObjectResolver` to instantiate and inject prefabs or create child scopes.
- LifetimeScope: Inject Hierarchy (on by default), Parent Type for scenes loaded separately, project scope prefab.
- `WithParameter`, `RegisterBuildCallback` and `IAsyncStartable`.
- Fixed: entry point exceptions were silently dropped in release players. `[Inject]` members survive code stripping.
- Faster child scopes and fewer allocations.
- Upgrading: components under a LifetimeScope are now injected automatically (turn off Inject Hierarchy to keep the old
  behaviour), and the old `DependencyInjection/Foundation` folder should be deleted.

## Media (AssetStore/Media)

- Icon 160x160, card 420x280 and cover 1950x1300 from make_art.py.
- 6 screenshots 1920x1080 from make_shots.py, composed over real showcase captures in Captures/Showcase.
- Trailer `RD.DependencyInjection_trailer.mp4` (1080p60, 65 s, silent) from make_video.py and Captures/Video/tour.mp4.
  Upload it to YouTube or Vimeo and add the link to the listing media.

## Regenerating captures

1. Unity: Tools/RD/Showcase/Build Capture Player.
2. Shots: `Build/Showcase/RDDIShowcase.exe -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -showcase-capture AssetStore/Captures/Showcase`
3. Video: the same with `-no-flip -showcase-record AssetStore/Captures/Video/tour.mp4 -ffmpeg <ffmpeg.exe>`
4. `python AssetStore/make_shots.py` and `python AssetStore/make_video.py`.
