using System;
using System.Threading;
using UnityEngine;

namespace RD.DependencyInjection
{
	internal static partial class UnityThread
	{
#if UNITY_EDITOR
		private static readonly int MainThreadId = Thread.CurrentThread.ManagedThreadId;

		[UnityEditor.InitializeOnLoadMethod]
		private static void InitializeEditorThread() => EnsureMainThread();
#else
		private static int _mainThreadId;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void CaptureMainThread() => _mainThreadId = Thread.CurrentThread.ManagedThreadId;

		private static int MainThreadId => _mainThreadId;
#endif

		internal static bool IsMainThread => MainThreadId == Thread.CurrentThread.ManagedThreadId;

		internal static void EnsureMainThread()
		{
			if (!IsMainThread)
			{
				throw new InvalidOperationException("Unity integration must run on the Unity main thread.");
			}
		}
	}
}
