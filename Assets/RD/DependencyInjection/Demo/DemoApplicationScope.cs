using System.Collections.Generic;

namespace RD.DependencyInjection.Demo
{
	public sealed class DemoApplicationScope : LifetimeScope
	{
		protected override void Configure(ContainerBuilder builder)
		{
			builder.Register<DemoClock>(Lifetime.Singleton).NonLazy();
			builder.Register<DemoPlayerSize>(Lifetime.Singleton);
			builder.Register<ISpeedModifier, BaseSpeed>(Lifetime.Singleton).IntoCollection();
			builder.Register<ISpeedModifier, BonusSpeed>(Lifetime.Singleton).IntoCollection();
		}
	}

	public sealed class DemoClock
	{
		public float Elapsed { get; set; }
	}

	public sealed class DemoPlayerSize
	{
		private const float Scale = 1.15f;
		public float Value => Scale;
	}

	public interface ISpeedModifier
	{
		float Speed { get; }
	}

	public sealed class BaseSpeed : ISpeedModifier
	{
		private const float DegreesPerSecond = 35f;
		public float Speed => DegreesPerSecond;
	}

	public sealed class BonusSpeed : ISpeedModifier
	{
		private const float DegreesPerSecond = 15f;
		public float Speed => DegreesPerSecond;
	}

	public sealed class PlayerMotion
	{
		public PlayerMotion(IReadOnlyList<ISpeedModifier> modifiers)
		{
			foreach (ISpeedModifier modifier in modifiers)
			{
				Speed += modifier.Speed;
			}
		}

		public float Speed { get; }
	}
}
