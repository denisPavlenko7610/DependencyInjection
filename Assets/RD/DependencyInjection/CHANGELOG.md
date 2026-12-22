# Changelog

## 1.0.2

- Every scope provides itself as `IObjectResolver`. Spawners and factories can inject it and call `Instantiate`,
  `Inject`, `InjectGameObject` and `CreateScope` on it.
- **Inject Hierarchy** on LifetimeScope, on by default: after Build, `[Inject]` methods run on every MonoBehaviour
  under the scope. Scenes that relied on unregistered components staying uninjected must turn it off.
- **Parent Type** on LifetimeScope finds the parent among loaded scenes, so additive scenes no longer need manual
  `Build(parent)` calls.
- `WithParameter` for constructor values and `RegisterBuildCallback`.
- Optional project scope prefab, set in **Window → RD → DI Project Settings**, that parents every scope without one.
- `IAsyncStartable` entry points with Unity `Awaitable`, cancelled when their scope closes.
- `[Inject]` derives from `PreserveAttribute`, so marked members survive managed code stripping.
- Faster child scopes: a scope that only adds services validates its own registrations instead of the whole
  ancestor graph. Collection resolves and entry point dispatch allocate and cast less.
- Fixed: exceptions from entry point Start and frame callbacks were silently dropped in release players.
- The `RD.DependencyInjection.Internal` helper assembly is gone; delete `DependencyInjection/Foundation` after
  upgrading. Code that used its public helper types must bring its own.
- Deprecated `RegisterGenerated`, `UseGeneratedInjection` and `GenerateDependencyInjectionAttribute`. They will be
  removed in 2.0.

## 1.0.1

- New interactive showcase: why RD DI, quick start, feature comparison, live scope tree, diagnostics with fixes and a
  live benchmark. Replaces the old demo scene content.
- New **Window → RD → DI Portal** welcome window with quick links and a "Don't show this again" option.
- Scope inspector: clearer layout, and a **LifetimeScope** inspector with an **Open in DI Scopes** button.
- Faster resolves: each scope caches where a service is registered. Cached Singleton and Scoped resolves are
  about 3.5 times faster than in 1.0.0.

## 1.0.0

- First public release.
