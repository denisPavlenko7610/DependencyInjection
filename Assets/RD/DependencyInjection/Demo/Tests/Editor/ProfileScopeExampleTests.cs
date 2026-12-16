using NUnit.Framework;

namespace RD.DependencyInjection.Demo.Tests
{
	public sealed class ProfileScopeExampleTests
	{
		[Test]
		public void ProfileScopeExampleCompletes()
		{
			Assert.DoesNotThrow(ProfileScopeExample.Run);
		}
	}
}
