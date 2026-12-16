# Dependency injection demo

Open `Demo/DependencyInjectionExample.unity` and enter Play. The application scope owns a shared clock and two
movement modifiers. The scene scope injects an existing component and starts a C# entry point. It creates a
player scope, resolves a prefab component and passes an offset through a factory. Every three seconds it closes
the previous scope and its prefab, then creates a new player graph.

Open **Window → RD → Dependency Injection** to watch scope links, registrations and cached instances update live,
or select the scene's LifetimeScope and press **Open in DI Scopes**. The clock is eager, player size is lazy, and the constructor of `PlayerMotion` gets the modifier
collection. The prefab's `DemoPlayerView.Construct` receives the clock before activation.

`Demo/ProfileScopeExample.cs` demonstrates managed scope isolation and deterministic subscription cleanup.
Call `ProfileScopeExample.Run()` or run the corresponding EditMode test.
