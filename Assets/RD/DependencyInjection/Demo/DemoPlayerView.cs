using UnityEngine;

namespace RD.DependencyInjection.Demo
{
	public sealed class DemoPlayerView : MonoBehaviour
	{
		[Inject]
		public void Construct(DemoClock clock)
		{
			Clock = clock;
		}

		public DemoClock Clock { get; private set; }
	}
}
