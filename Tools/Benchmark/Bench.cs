using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.Scripting;
using Rd = RD.DependencyInjection;
using Vc = VContainer;

/// <summary>Same object graphs resolved by RD DI and VContainer. Reports median time and managed bytes per operation.</summary>
public sealed class Bench : MonoBehaviour
{
	private const int Runs = 9;
	private readonly StringBuilder _report = new StringBuilder();

	private void Start()
	{
		var rdBuilder = new Rd.ContainerBuilder();
		rdBuilder.Register<Leaf>(Rd.Lifetime.Singleton);
		rdBuilder.Register<ScopedService>(Rd.Lifetime.Scoped);
		rdBuilder.Register<Empty>(Rd.Lifetime.Transient);
		rdBuilder.Register<Three>(Rd.Lifetime.Transient);
		rdBuilder.Register<Branch>(Rd.Lifetime.Transient);
		rdBuilder.Register<Graph>(Rd.Lifetime.Transient);
		rdBuilder.Register<A>(Rd.Lifetime.Singleton);
		rdBuilder.Register<B>(Rd.Lifetime.Singleton);
		rdBuilder.Register<IItem, Item1>(Rd.Lifetime.Singleton).IntoCollection();
		rdBuilder.Register<IItem, Item2>(Rd.Lifetime.Singleton).IntoCollection();
		rdBuilder.Register<IItem, Item3>(Rd.Lifetime.Singleton).IntoCollection();
		var rd = rdBuilder.Build();

		var vc = VcSetup.Root();

		var rdScope = rd.CreateScope();
		var vcScope = vc.CreateScope();

		Measure("Resolve cached Singleton", 200000, () => rd.Resolve<Leaf>(), () => Vc.IObjectResolverExtensions.Resolve<Leaf>(vc));
		Measure("Resolve cached Scoped", 200000, () => rdScope.Resolve<ScopedService>(), () => Vc.IObjectResolverExtensions.Resolve<ScopedService>(vcScope));
		Measure("Transient, no dependencies", 50000, () => rd.Resolve<Empty>(), () => Vc.IObjectResolverExtensions.Resolve<Empty>(vc));
		Measure("Transient, 3 dependencies", 50000, () => rd.Resolve<Three>(), () => Vc.IObjectResolverExtensions.Resolve<Three>(vc));
		Measure("Transient graph, 7 objects", 20000, () => rd.Resolve<Graph>(), () => Vc.IObjectResolverExtensions.Resolve<Graph>(vc));
		Measure("Collection of 3", 50000, () => rd.Resolve<IReadOnlyList<IItem>>(), () => Vc.IObjectResolverExtensions.Resolve<IReadOnlyList<IItem>>(vc));
		Measure("Empty child scope", 10000, () => rd.CreateScope().Dispose(), () => vc.CreateScope().Dispose());
		Measure("Child scope, 3 registrations", 3000,
			() =>
			{
				using var scope = rd.CreateScope(b =>
				{
					b.Register<C>(Rd.Lifetime.Scoped);
					b.Register<D>(Rd.Lifetime.Scoped);
					b.Register<E>(Rd.Lifetime.Scoped);
				});
				scope.Resolve<E>();
			},
			() =>
			{
				using var scope = vc.CreateScope(VcSetup.Child);
				Vc.IObjectResolverExtensions.Resolve<E>(scope);
			});

		int generated = 0;
		foreach (var type in typeof(Bench).Assembly.GetTypes())
		{
			if (type.Name.Contains("GeneratedInjector")) generated++;
		}
		UnityEngine.Debug.Log("BENCH generated injectors: " + generated + "\n" + _report);
		Application.Quit();
	}

	private void Measure(string name, int count, Action rd, Action vc)
	{
		var a = Sample(count, rd);
		var b = Sample(count, vc);
		_report.AppendLine($"ROW|{name}|{a.Nanoseconds:0}|{b.Nanoseconds:0}|{a.Bytes:0}|{b.Bytes:0}");
	}

	private static (double Nanoseconds, double Bytes) Sample(int count, Action action)
	{
		var times = new List<double>();
		var bytes = new List<double>();
		for (int run = 0; run <= Runs; run++)
		{
			GC.Collect();
			GarbageCollector.GCMode = GarbageCollector.Mode.Disabled;
			long memory = GC.GetTotalMemory(false);
			var watch = Stopwatch.StartNew();
			for (int i = 0; i < count; i++) action();
			watch.Stop();
			long used = GC.GetTotalMemory(false) - memory;
			GarbageCollector.GCMode = GarbageCollector.Mode.Enabled;
			if (run == 0) continue; // warm-up
			times.Add(watch.Elapsed.TotalMilliseconds * 1e6 / count);
			bytes.Add((double)used / count);
		}
		times.Sort();
		bytes.Sort();
		return (times[Runs / 2], bytes[Runs / 2]);
	}
}

public sealed class Leaf { }
public sealed class ScopedService { }
public sealed class Empty { }
public sealed class A { }
public sealed class B { }
public sealed class Three { public Three(Leaf leaf, A a, B b) { } }
public sealed class Branch { public Branch(Empty first, Empty second) { } }
public sealed class Graph { public Graph(Branch left, Branch right) { } }
public sealed class C { }
public sealed class D { public D(C c) { } }
public sealed class E { public E(D d, Leaf leaf) { } }
public interface IItem { }
public sealed class Item1 : IItem { }
public sealed class Item2 : IItem { }
public sealed class Item3 : IItem { }
