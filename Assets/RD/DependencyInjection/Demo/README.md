# Dependency injection demo

Open `Demo/DependencyInjectionExample.unity` and enter Play, or press **Open the showcase** in
**Window → RD → DI Portal**. The showcase is a UI Toolkit app with six pages:

1. **Why RD DI**: the main advantages at a glance.
2. **Quick start**: register, inject and run in three steps.
3. **How it compares**: features next to VContainer, Zenject and Reflex, from their official documentation.
4. **Scope tree**: real containers. Add sessions and players, resolve them, close a branch and watch the dispose order.
5. **Diagnostics**: each button builds a real broken composition and shows the error, its dependency path and a fix.
6. **Performance**: a live benchmark of resolve and scope operations on this device.

The showcase itself is composed by `ShowcaseScope`, a `LifetimeScope` that registers the pages as a collection.
While it runs, open **Window → RD → Dependency Injection** to inspect the live scopes, or select the scene's
LifetimeScope and press **Open in DI Scopes**.

`Demo/ProfileScopeExample.cs` demonstrates managed scope isolation and deterministic subscription cleanup.
Call `ProfileScopeExample.Run()` or run the corresponding EditMode test.
