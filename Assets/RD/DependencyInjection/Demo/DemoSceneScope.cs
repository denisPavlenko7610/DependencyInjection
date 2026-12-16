using System;
using UnityEngine;

namespace RD.DependencyInjection.Demo
{
	public sealed class DemoSceneScope : LifetimeScope
	{
		private const string PlayerScopeName = "PlayerLifetimeScope";
		private const float SessionSeconds = 3f;
		[SerializeField] private DemoPlayerView _sceneView;
		[SerializeField] private DemoPlayerView _playerPrefab;
		private LifetimeScope _player;
		private DemoPlayerView _spawned;
		private PlayerMotion _motion;
		private float _nextSession;

		protected override void Configure(ContainerBuilder builder)
		{
			builder.RegisterComponent(_sceneView);
			builder.RegisterInstance(this);
			builder.RegisterEntryPoint<DemoSceneLoop>();
		}

		internal void Advance(DemoPlayerView sceneView)
		{
			sceneView.Clock.Elapsed += Time.deltaTime;
			if (_spawned == null || sceneView.Clock.Elapsed >= _nextSession)
			{
				ReplacePlayer();
				_nextSession = sceneView.Clock.Elapsed + SessionSeconds;
			}
			_spawned.transform.Rotate(Vector3.up, _motion.Speed * Time.deltaTime);
		}

		private void ReplacePlayer()
		{
			if (_player != null)
			{
				_player.Close();
				Destroy(_player.gameObject);
			}
			_player = CreateChild(builder =>
			{
				builder.Register<PlayerMotion>(Lifetime.Scoped);
				builder.RegisterComponentInNewPrefab(_playerPrefab, Lifetime.Scoped).Override();
				builder.RegisterFactory<float, VectorOffset>(_ => x => new VectorOffset(x), Lifetime.Scoped);
			}, PlayerScopeName);
			_spawned = _player.Container.Resolve<DemoPlayerView>();
			_motion = _player.Container.Resolve<PlayerMotion>();
			VectorOffset offset = _player.Container.Resolve<Func<float, VectorOffset>>()(Mathf.Sin(_spawned.Clock.Elapsed));
			_spawned.transform.localPosition += offset.Value;
			_spawned.transform.localScale *= _player.Container.Resolve<DemoPlayerSize>().Value;
		}
	}

	public sealed class VectorOffset
	{
		public VectorOffset(float x) => Value = new Vector3(x, 0f, 0f);
		public Vector3 Value { get; }
	}

	public sealed class DemoSceneLoop : ITickable
	{
		private readonly DemoSceneScope _scope;
		private readonly DemoPlayerView _view;

		public DemoSceneLoop(DemoSceneScope scope, DemoPlayerView view)
		{
			_scope = scope;
			_view = view;
		}

		public void Tick() => _scope.Advance(_view);
	}
}
