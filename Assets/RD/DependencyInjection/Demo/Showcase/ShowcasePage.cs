using System;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Demo
{
	/// <summary>
	/// One tab of the showcase. Pages are registered in <see cref="ShowcaseScope"/> and constructed by the container.
	/// A page builds its UI once, starts its work on Enter and releases every scope it owns on Exit and Dispose.
	/// </summary>
	internal abstract class ShowcasePage : IDisposable
	{
		public abstract string Title { get; }

		public abstract string Subtitle { get; }

		/// <summary>A short code line shown in the header.</summary>
		public abstract string Snippet { get; }

		/// <summary>Containers this page currently keeps alive, shown in the sidebar footer.</summary>
		public virtual int LiveScopes => 0;

		public VisualElement Root { get; private set; }

		public void Build()
		{
			Root = new VisualElement();
			Root.AddToClassList("page");
			Construct(Root);
		}

		public virtual void Enter()
		{
		}

		public virtual void Exit()
		{
		}

		public virtual void Tick()
		{
		}

		public virtual void Dispose()
		{
		}

		protected abstract void Construct(VisualElement root);
	}
}
