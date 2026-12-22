# RD.DependencyInjection

Scoped composition for managed services and Unity components in Unity 6000.0 or newer. Applications own their composition roots.
Game services can use ordinary constructors and remain independent of the container.

## Install

Import the package into Unity 6000.0 or newer. Everything lands in `Assets/RD/DependencyInjection`. The `Editor` folder adds the
scope inspector and the **Window → RD → DI Portal** welcome window, which opens once on the first start (tick
**Don't show this again** to keep it closed). `Demo` and `Tests` are optional and can be deleted. Release notes:
[CHANGELOG](CHANGELOG.md).

## Quick start

```csharp
var builder = new ContainerBuilder();
builder.RegisterInstance(settings);
builder.Register<IProfileRepository, ProfileRepository>(Lifetime.Singleton);

using Container application = builder.Build("Application");
using Container player = application.CreateScope(local =>
{
    local.Register<PlayerState>(Lifetime.Scoped);
    local.Register<PlayerPresenter>(Lifetime.Scoped);
}, "Player");

PlayerPresenter presenter = player.Resolve<PlayerPresenter>();
```

Each scope owns frozen local definitions and walks ancestor tables on lookup. A parent cannot see a child's definitions.
Choose a single public constructor or mark one instance constructor with `[Inject]`. Every constructor parameter
requires a registration, including optional parameters. Use resolution at composition and factory boundaries.

Use [Unity integration](#unity-integration) when a scene or prefab owns the scope. See
[diagnostics, threading and AOT](#diagnostics-threading-and-aot) for AOT notes.

## Registration and resolution

| API                                                                                            | Behavior                                                                                                                                  |
|------------------------------------------------------------------------------------------------|-------------------------------------------------------------------------------------------------------------------------------------------|
| `Register<T>(lifetime)`, `Register(Type, lifetime)`                                            | Expose the concrete type by default                                                                                                       |
| `Register<TService, TImplementation>(lifetime)`, `Register(service, implementation, lifetime)` | Expose only the specified contract by default                                                                                             |
| `As<T>()`, `As(Type)`, `AsSelf()`                                                              | The first explicit exposure replaces the default. Subsequent calls add aliases to the same registration                                   |
| `AsImplementedInterfaces()`                                                                    | Expose implemented interfaces in stable name order, excluding disposal and DI lifecycle contracts                                         |
| `RegisterInstance(instance)`, `RegisterInstance(Type, object)`                                 | Borrow an instance, with its runtime type available through `AsSelf()`                                                                    |
| `RegisterFactory<T>(create, lifetime)`, `RegisterFactory(Type, create, lifetime)`              | Register a factory for a container-owned service                                                                                          |
| `RegisterFactory<TArgument, TResult>(create, lifetime)`                                        | Register a scope-bound `Func<TArgument, TResult>` whose products are caller-owned                                                         |
| `Override()`                                                                                   | Deliberately shadow ancestor registrations for the exposed service keys                                                                   |
| `IntoCollection()`                                                                             | Contribute to a group. All duplicate registrations in the same scope must opt in                                                          |
| `WithParameter(value)`, `WithParameter(name, value)`                                           | Pass a value to a constructor parameter, matched by exact type or by name. An unmatched value fails Build                                   |
| `RegisterBuildCallback(resolver => …)`                                                         | Run after NonLazy services and hierarchy injection, before `Initialize`. Child scopes cannot be created inside it                           |
| `Keyed(key)`                                                                                   | Assign a stable key to all aliases in the registration. Use keys with stable equality and hash codes                                      |
| `NonLazy()`                                                                                    | Create and cache the local closed Singleton or Scoped registration during Build exactly once                                              |
| `Build(name)`, `CreateScope(configure, name)`                                                  | Freeze declarations. Each builder accepts a single Build attempt                                                                          |
| `Resolve<T>(key)`, `Resolve(type, key)`                                                        | Resolve the requested contract, or throw on a missing or ambiguous registration                                                           |
| `TryResolve<T>(out value, key)`, `TryResolve(type, out value, key)`                            | Return false for an absent registration. Graph failures and user exceptions propagate                                                     |
| `IsRegistered<T>(key)`, `IsRegistered(type, key)`                                              | Check visible declarations and synthetic collections. An open declaration can be visible even when a closed type violates its constraints |
| `Name`, `IsDisposed`, `Dispose()`                                                              | Inspect scope state or synchronously close its branch                                                                                     |

Every scope provides itself as `IObjectResolver` without a registration. A Singleton receives a resolver for its
declaring scope that keeps rejecting Scoped dependencies, and a Scoped service receives the requesting scope. Through the resolver, a spawner or factory can call `Instantiate`,
`Inject`, `InjectGameObject` and `CreateScope`. `IObjectResolver` cannot be registered.

Use `.As<IService>().AsSelf()` to expose both an interface and implementation. Duplicate single registrations in the
same scope fail, even if marked `Override()`. A child must opt into replacement or collection contribution when an
ancestor exposes a matching service.

`IReadOnlyList<T>`, `IEnumerable<T>` and `T[]` produce eager array snapshots, including an empty array where applicable.
Contributions run from the oldest visible ancestor to the requesting scope and follow registration order within each
scope.
`Override()` cuts off ancestor contributions for that key. A single resolve from a multi-member group is ambiguous.
Keyed and unkeyed services are independent. `[InjectKey(key)]` selects a constructor or method parameter's key.
Attribute keys must be valid C# attribute arguments, such as enum values or strings.

`Register(typeof(IRepository<>), typeof(Repository<>), lifetime)` maps arguments by position with matching generic
arity. An exact closed registration takes precedence within a scope. Open registrations cache shared closed metadata
for aliases. Constraints and the closed graph are checked when the type is first needed. Use explicit closed
registrations when a player cannot guarantee the required AOT code and metadata.

## Lifetime and ownership

- **Singleton** belongs to its declaring scope. Its dependencies resolve from that scope, including when a descendant
  makes the first request.
- **Scoped** belongs to the requesting scope. Descendants share definitions and build their own scoped instances.
- **Transient** is created on demand. Disposable products remain owned until the constructing scope closes.
- **Borrowed instances and components** stay with their original owner. Existing components are injected eagerly in the
  scope that registered them. That scope supplies their dependencies even when a descendant resolves the component.
- **Runtime-argument factories** create caller-owned products, independently of the lifetime of the delegate itself.
  Their resolved dependencies retain their original lifetime and ownership.

Dispose closes descendants first and releases resources in reverse order of creation. Cleanup attempts every resource
and reports failures through `AggregateException`. Repeating Dispose on the same closing or closed scope is safe.
Disposing another scope during active teardown is rejected. A closing ancestor blocks operations on its descendants.
Dispose and new child creation are rejected while construction is active. A failed Build closes the incomplete
branch. Successful instances cached by an already-existing ancestor remain with that ancestor.

The tree tracks disposable ownership by reference identity, including objects previously disposed by a sibling.
It rejects known borrowed objects and products already owned by another registration or scope. Separate roots and
external ownership that was never declared are outside this check. Factories may conceal dependencies or ownership in
closures. Requests through the provided resolver are checked dynamically, including on cache hits and deferred calls.
Singleton captures of Scoped services are rejected through transients, collections and factories. A Singleton can
own a Transient with a valid graph. Arbitrary effects of a user constructor, method or factory remain its
responsibility.

## Unity integration

Subclass `LifetimeScope` and override `Configure(ContainerBuilder)`. The inspector has four settings:

- **Auto Build** composes the scope in Awake. LifetimeScope runs before default scripts, so objects in a loading
  scene are injected before their own Awake.
- **Parent** links a scope in the same scene.
- **Parent Type** finds the parent among loaded scenes by its LifetimeScope type. Use it for additive scenes and a
  persistent application scope. Exactly one active scope of that type must be loaded; otherwise Build fails with
  a message that names the missing or duplicate scope. Parent takes precedence when both are set.
- **Inject Hierarchy** (on by default) calls `[Inject]` methods on every MonoBehaviour under the scope's GameObject
  during Build, after eager construction and before `IInitializable.Initialize`, stopping at nested scopes. A failed
  injection closes the new scope and fails Build.

**Project scope.** For services that live as long as the application, open **Window → RD → DI Project Settings** and
assign a LifetimeScope prefab. It is created on first use, survives scene loads and becomes the parent of every
LifetimeScope that has no Parent, Parent Type or explicit owner.

Manual `Build(parent, configure)` accepts an explicit owner and overrides both parent settings. Use an independently
owned root GameObject for the application scope and `DontDestroyOnLoad` when it must persist across scenes.

`CreateChild(configure, scopeName)` and `CreateChildFromPrefab(prefab, parent, configure)` build a scope before
activating the object. The Unity owner closes its graph in OnDestroy, including scene unload. Explicitly call
`Close()` on manually built objects that never became active, because Unity can skip their OnDestroy.
`Close()` releases dependencies and leaves the scope GameObject to its scene or caller.

| API                                                                                    | Behavior                                                                                                        |
|----------------------------------------------------------------------------------------|-----------------------------------------------------------------------------------------------------------------|
| `RegisterComponent(component)`                                                         | Borrow and inject an existing component during Build                                                            |
| `RegisterComponentInHierarchy<T>()`                                                    | Find exactly one component inside the current LifetimeScope hierarchy                                           |
| `RegisterComponentInHierarchy<T>(Transform)`, `RegisterComponentInHierarchy<T>(Scene)` | Find exactly one component under a supplied root or in a loaded scene                                           |
| `RegisterComponentInNewPrefab(prefab, lifetime, parent)`                               | Create and own the clone's GameObject                                                                           |
| `RegisterComponentOnNewGameObject<T>(lifetime, name, parent)`                          | Add a component to a newly owned GameObject                                                                     |
| `Inject(target, reinject: false)`                                                      | Invoke the target's explicitly annotated methods                                                                |
| `InjectGameObject(root, reinject: false)`                                              | Inject MonoBehaviours in the hierarchy, including inactive objects, stopping at nested LifetimeScope boundaries |
| `Instantiate(prefab, parent)`                                                          | Inject a GameObject or component prefab clone and return ownership to the caller                                |
| `IObjectResolver` extensions                                                           | `Instantiate`, `Inject`, `InjectGameObject` and `CreateScope` on an injected resolver                           |
| `RegisterEntryPoint<T>()`                                                              | Register a local eager Scoped participant that implements at least one lifecycle contract                       |

Hierarchy searches run once at registration and include inactive objects. Zero or multiple matches produce errors.
Method plans run from base type to derived, in metadata order within each type, and invoke each marked virtual slot
once. All arguments for an object are resolved before its first method is called. Successful injection is deduplicated
per tree. A failure after invocation begins leaves a partial state and requires explicit `reinject: true`.
Fields and properties are outside this API.

New prefab clones start under an inactive staging parent. The container injects them before restoring their original
`activeSelf`. An inactive destination hierarchy keeps Awake and OnEnable deferred until activation. Failed injection
cleans up the clone. Use `CreateChildFromPrefab` for prefab roots with LifetimeScope. For existing active Unity
objects, Awake may have run before composition. Check dependencies after successful Build or arrange initial inactivity.
Destroyed Unity objects are rejected on resolve, including cached instances.

`IInitializable.Initialize` runs after eager construction. A failure aborts Build. `IStartable.Start` runs at
Unity Start, or at manual Build if that phase has already passed. `ITickable.Tick`, `IFixedTickable.FixedTick` and
`ILateTickable.LateTick` map to the matching Unity callbacks, once per entry point in registration order.
`IAsyncStartable.StartAsync(CancellationToken)` returns a Unity `Awaitable`, starts after `IStartable`, and its token
is cancelled when the scope closes. Exceptions from Start, asynchronous start and frame callbacks are reported with `Debug.LogException`, and dispatch
continues. Closing from Tick immediately stops dispatch for that scope. Pure C# Container runs Initialize only.

## Diagnostics, threading and AOT

Original factory and constructor exceptions propagate with a resolution trace in
`exception.Data[Container.DependencyPathDataKey]`. Method injection failures report the scope, method and possible
partial invocation. **Window → RD → Dependency Injection** shows active main-thread scopes as a tree. For the selected
scope it lists registrations with lifetime, key and flags, whether each instance is cached, and every dependency with
the scope that provides it; click a dependency to jump to its provider. Search and lifetime filters narrow the list,
and Auto refreshes it in Play Mode when the graph changes. The LifetimeScope inspector shows the build state and opens
its scope in the window. Snapshots hold type names and Unity object references only, and containers are tracked weakly.

Core instances belong to the thread that created them. Unity operations separately require the Unity main thread.
A resolved thread-safe service can run on a background thread within its own lifetime. Keep containers and
scope-bound resolvers on their owner thread.

Reflection caches constructor and method metadata. `[Inject]` derives from Unity's `PreserveAttribute`, so marked constructors and methods survive managed stripping. With IL2CPP, **Managed Stripping Level: Minimal** keeps your constructors as they are. Higher levels remove unmarked constructors, including implicit parameterless ones: mark them with `[Inject]` or preserve the types in `link.xml`. Explicit factories can use direct calls.

<details>
<summary>Migration from VContainer</summary>

| VContainer                                            | RD.DependencyInjection                                                    |
|-------------------------------------------------------|---------------------------------------------------------------------------|
| `Configure(IContainerBuilder)`                        | `Configure(ContainerBuilder)`                                             |
| `CreateScope`, `CreateChild`, `CreateChildFromPrefab` | Corresponding Container and LifetimeScope operations                      |
| Project LifetimeScope                                 | Project scope prefab in **DI Project Settings**                           |
| Parent reference, parent enqueue                      | **Parent Type** on the scene scope, or `Build(parent)`                    |
| `WithParameter`, `RegisterBuildCallback`              | The same names                                                            |
| `autoInjectGameObjects`                               | **Inject Hierarchy** for everything under the scope                       |
| `IObjectResolver.Instantiate`                         | The same calls on an injected `IObjectResolver`                           |
| `IAsyncStartable`                                     | `IAsyncStartable` with Unity `Awaitable`                                  |
| `Register`, `As*`, `RegisterInstance`                 | Managed registrations and explicit aliases and ownership                  |
| Singleton, Scoped, Transient                          | Declaring-scope Singleton, requesting-scope Scoped, per-request Transient |
| Multiple implementations                              | `IntoCollection()` or an explicit ancestor `Override()`                   |
| Keyed registrations and parameters                    | `Keyed`, keyed Resolve and `[InjectKey]`                                  |
| `RegisterComponent*`, Inject, Instantiate             | Component registration and explicit clone ownership                       |
| Entry points on PlayerLoop                            | `RegisterEntryPoint<T>()` on a LifetimeScope runner                       |
| Constructor, method, field and property injection     | Constructor and method injection                                          |
| Diagnostics                                           | Editor snapshots and exception paths                                      |

See the VContainer guides for [lifetime](https://vcontainer.hadashikick.jp/scoping/lifetime-overview),
[component registration](https://vcontainer.hadashikick.jp/registering/register-monobehaviour),
[scene scopes](https://vcontainer.hadashikick.jp/scoping/generate-child-via-scene) and
[code generation](https://vcontainer.hadashikick.jp/optimization/source-generator).

</details>

## Examples

Open `Demo/DependencyInjectionExample.unity` and enter Play, or use **Window → RD → DI Portal → Open the showcase**.
The showcase explains the package in six pages, including a live scope tree, real diagnostics and a live benchmark;
see [Demo/README](Demo/README.md). `Demo/ProfileScopeExample.cs` illustrates pure C# scope isolation and subscription
cleanup.
Tests live under `Tests/Editor`, `Tests/PlayMode` and `Demo/Tests/Editor` and require Unity Test Framework.