using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using RD.DependencyInjection.Demo;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace RD.RepoTools
{
	/// <summary>
	/// Store media director for the showcase player. Not part of the Asset Store package.
	/// <c>-showcase-record &lt;out.mp4&gt; -ffmpeg &lt;ffmpeg.exe&gt;</c> records a real-time video of a scripted tour;
	/// <c>-showcase-capture &lt;folder&gt;</c> runs the same tour and saves PNG shots. The player quits when done.
	/// </summary>
	public sealed class ShowcaseDirector : MonoBehaviour
	{
		private const int Fps = 60;
		private const float CursorTravel = 0.45f;

		private string _record;
		private string _ffmpeg;
		private string _captureFolder;
		private bool _flip;
		private ShowcaseController _controller;
		private VisualElement _root;
		private VisualElement _cursor;
		private Vector2 _cursorPosition;
		private float _start;
		private bool _capturing;
		private RenderTexture _target;
		private Process _process;
		private Thread _writer;
		private BlockingCollection<(double Time, byte[] Data)> _frames;
		private int _pending;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void Install()
		{
			string record = Arg("-showcase-record");
			string capture = Arg("-showcase-capture");
			if (record == null && capture == null)
			{
				return;
			}
			ShowcaseDirector director = new GameObject("[ShowcaseDirector]").AddComponent<ShowcaseDirector>();
			director._record = record;
			director._captureFolder = capture;
			director._ffmpeg = Arg("-ffmpeg") ?? "ffmpeg";
			director._flip = Array.IndexOf(Environment.GetCommandLineArgs(), "-no-flip") < 0;
		}

		private static string Arg(string name)
		{
			string[] args = Environment.GetCommandLineArgs();
			int index = Array.IndexOf(args, name);
			return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
		}

		private IEnumerator Start()
		{
			QualitySettings.vSyncCount = 0;
			Application.targetFrameRate = Fps;
			while (_controller == null || _controller.PageCount == 0)
			{
				_controller = FindAnyObjectByType<ShowcaseController>();
				yield return null;
			}
			_root = FindAnyObjectByType<UIDocument>().rootVisualElement;
			// The real OS pointer must not hover the UI: a transparent shield takes it. Scripted clicks are sent directly.
			VisualElement shield = new VisualElement { name = "director-shield" };
			shield.style.position = Position.Absolute;
			shield.style.left = shield.style.top = shield.style.right = shield.style.bottom = 0;
			_root.Add(shield);
			CreateCursor();
			yield return new WaitForSecondsRealtime(0.5f);

			if (_captureFolder != null)
			{
				Directory.CreateDirectory(_captureFolder);
			}
			if (_record != null)
			{
				StartRecording();
			}

			_start = Time.realtimeSinceStartup;
			foreach (Page page in Script())
			{
				if (page.Index == 0)
				{
					_controller.ShowPage(0);
				}
				else
				{
					yield return Click(ByClass("nav-item", page.Index));
				}
				float pageStart = Time.realtimeSinceStartup;
				foreach ((float at, Func<IEnumerator> step) in page.Steps)
				{
					while (Time.realtimeSinceStartup - pageStart < at)
					{
						yield return null;
					}
					yield return step();
				}
				while (Time.realtimeSinceStartup - pageStart < page.Duration)
				{
					yield return null;
				}
			}

			if (_record != null)
			{
				yield return StopRecording();
			}
			Application.Quit();
		}

		// ---------------------------------------------------------------- tour

		private sealed class Page
		{
			internal int Index;
			internal float Duration;
			internal readonly List<(float, Func<IEnumerator>)> Steps = new();

			internal Page At(float seconds, Func<IEnumerator> step)
			{
				Steps.Add((seconds, step));
				return this;
			}
		}

		private IEnumerable<Page> Script()
		{
			yield return new Page { Index = 0, Duration = 8.5f }
				.At(2.2f, () => Shot("overview"))
				.At(2.6f, () => Point(ByClass("feature", 0)))
				.At(4.2f, () => Point(ByClass("feature", 3)))
				.At(5.8f, () => Point(ByClass("feature", 5)));
			yield return new Page { Index = 1, Duration = 9f }
				.At(1.4f, () => Point(ByClass("step", 0)))
				.At(3.9f, () => Shot("quick-start"))
				.At(4.4f, () => Point(ByClass("step", 1)))
				.At(6.6f, () => Point(ByClass("flow-node", 3)));
			yield return new Page { Index = 2, Duration = 8.5f }
				.At(1.5f, () => Shot("comparison"))
				.At(2.0f, () => Point(ByClass("compare-row--body", 9)))
				.At(4.6f, () => Point(ByClass("compare-row--body", 10)));
			yield return new Page { Index = 3, Duration = 10.5f }
				.At(0.9f, () => Click(ButtonByText("+ Session", 0)))
				.At(2.4f, () => Click(ButtonByText("+ Player", 0)))
				.At(3.9f, () => Click(ButtonByText("+ Player", 1)))
				.At(5.4f, () => Click(ButtonByText("Resolve", 0)))
				.At(6.9f, () => Shot("scope-tree"))
				.At(7.2f, () => Click(ButtonByText("Close", 0)));
			yield return new Page { Index = 4, Duration = 10.5f }
				.At(0.8f, () => Click(ByClass("scenario", 1)))
				.At(3.4f, () => Click(ByClass("scenario", 2)))
				.At(5.0f, () => Shot("diagnostics"))
				.At(6.0f, () => Click(ByClass("scenario", 4)))
				.At(8.4f, () => Click(ByClass("scenario", 6)));
			yield return new Page { Index = 5, Duration = 8f }
				.At(6.8f, () => Shot("performance"));
		}

		// ---------------------------------------------------------------- actions

		private VisualElement ButtonByText(string text, int nth)
		{
			int seen = 0;
			Button found = null;
			_root.Query<Button>().Where(button => button.text == text && button.resolvedStyle.display != DisplayStyle.None)
				.ForEach(button =>
				{
					if (found == null && seen++ == nth)
					{
						found = button;
					}
				});
			return found;
		}

		private VisualElement ByClass(string className, int nth)
		{
			List<VisualElement> matches = _root.Query(null, className).ToList();
			return nth < matches.Count ? matches[nth] : null;
		}

		private Toggle ToggleByLabel(string prefix)
		{
			Toggle found = null;
			_root.Query<Toggle>().ForEach(toggle =>
			{
				if (found == null && toggle.label != null && toggle.label.StartsWith(prefix, StringComparison.Ordinal))
				{
					found = toggle;
				}
			});
			return found;
		}

		private IEnumerator Click(VisualElement target)
		{
			if (target == null)
			{
				UnityEngine.Debug.LogWarning("[ShowcaseDirector] click target not found");
				yield break;
			}
			yield return MoveCursor(target.worldBound.center);
			yield return Press();
			using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
			{
				submit.target = target;
				target.SendEvent(submit);
			}
		}

		private IEnumerator Point(VisualElement target)
		{
			if (target == null)
			{
				UnityEngine.Debug.LogWarning("[ShowcaseDirector] point target not found");
				yield break;
			}
			yield return MoveCursor(target.worldBound.center);
		}

		private IEnumerator Flip(Toggle toggle)
		{
			if (toggle == null)
			{
				yield break;
			}
			VisualElement box = toggle.Q(null, "unity-toggle__checkmark") ?? toggle;
			yield return MoveCursor(box.worldBound.center);
			yield return Press();
			toggle.value = !toggle.value;
		}

		private IEnumerator Slide(int value)
		{
			SliderInt slider = _root.Q<SliderInt>();
			if (slider == null)
			{
				yield break;
			}
			VisualElement dragger = slider.Q(null, "unity-base-slider__dragger");
			yield return MoveCursor(dragger.worldBound.center);
			yield return Press(false);
			int from = slider.value;
			const float duration = 0.6f;
			for (float time = 0; time < duration; time += Time.unscaledDeltaTime)
			{
				slider.value = Mathf.RoundToInt(Mathf.Lerp(from, value, Smooth(time / duration)));
				_cursorPosition = dragger.worldBound.center;
				PlaceCursor();
				yield return null;
			}
			slider.value = value;
			_cursorPosition = dragger.worldBound.center;
			PlaceCursor();
			_cursor.RemoveFromClassList("director-cursor--down");
		}

		private IEnumerator Shot(string name)
		{
			if (_captureFolder == null)
			{
				yield break;
			}
			_cursor.style.display = DisplayStyle.None;
			yield return null;
			yield return new WaitForEndOfFrame();
			Texture2D texture = ScreenCapture.CaptureScreenshotAsTexture();
			File.WriteAllBytes(Path.Combine(_captureFolder, name + ".png"), texture.EncodeToPNG());
			Destroy(texture);
			_cursor.style.display = DisplayStyle.Flex;
		}

		// ---------------------------------------------------------------- cursor

		private void CreateCursor()
		{
			_cursor = new VisualElement { pickingMode = PickingMode.Ignore, name = "director-cursor" };
			_cursor.style.position = Position.Absolute;
			_cursor.style.width = 30;
			_cursor.style.height = 30;
			_cursor.style.borderTopLeftRadius = _cursor.style.borderTopRightRadius =
				_cursor.style.borderBottomLeftRadius = _cursor.style.borderBottomRightRadius = 15;
			_cursor.style.backgroundColor = new Color(1f, 1f, 1f, 0.28f);
			_cursor.style.borderTopWidth = _cursor.style.borderBottomWidth =
				_cursor.style.borderLeftWidth = _cursor.style.borderRightWidth = 3;
			Color ring = new Color(1f, 1f, 1f, 0.95f);
			_cursor.style.borderTopColor = _cursor.style.borderBottomColor =
				_cursor.style.borderLeftColor = _cursor.style.borderRightColor = ring;
			_root.Add(_cursor);
			_cursorPosition = new Vector2(_root.worldBound.width * 0.6f, _root.worldBound.height * 0.6f);
			PlaceCursor();
		}

		private IEnumerator MoveCursor(Vector2 target)
		{
			Vector2 from = _cursorPosition;
			for (float time = 0; time < CursorTravel; time += Time.unscaledDeltaTime)
			{
				_cursorPosition = Vector2.Lerp(from, target, Smooth(time / CursorTravel));
				PlaceCursor();
				yield return null;
			}
			_cursorPosition = target;
			PlaceCursor();
		}

		private IEnumerator Press(bool release = true)
		{
			_cursor.style.scale = new Scale(new Vector3(0.7f, 0.7f, 1f));
			_cursor.style.backgroundColor = new Color(0.925f, 0.408f, 0.243f, 0.75f);
			for (float time = 0; time < 0.12f; time += Time.unscaledDeltaTime)
			{
				yield return null;
			}
			if (release)
			{
				_cursor.schedule.Execute(() =>
				{
					_cursor.style.scale = new Scale(Vector3.one);
					_cursor.style.backgroundColor = new Color(1f, 1f, 1f, 0.28f);
				}).ExecuteLater(140);
			}
			else
			{
				_cursor.AddToClassList("director-cursor--down");
				_cursor.schedule.Execute(() =>
				{
					_cursor.style.scale = new Scale(Vector3.one);
					_cursor.style.backgroundColor = new Color(1f, 1f, 1f, 0.28f);
				}).ExecuteLater(900);
			}
		}

		private void PlaceCursor()
		{
			Vector2 local = _root.WorldToLocal(_cursorPosition);
			_cursor.style.left = local.x - 15;
			_cursor.style.top = local.y - 15;
			_cursor.BringToFront();
		}

		private static float Smooth(float t)
		{
			t = Mathf.Clamp01(t);
			return t * t * (3f - 2f * t);
		}

		// ---------------------------------------------------------------- recording

		private void StartRecording()
		{
			int width = Screen.width;
			int height = Screen.height;
			_target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_record)));
			string flip = _flip ? "-vf vflip " : string.Empty;
			_process = Process.Start(new ProcessStartInfo
			{
				FileName = _ffmpeg,
				Arguments = $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {width}x{height} -r {Fps} -i - " +
				            $"{flip}-c:v libx264 -preset veryfast -crf 14 -pix_fmt yuv420p \"{_record}\"",
				UseShellExecute = false,
				RedirectStandardInput = true,
				CreateNoWindow = true,
			});
			_frames = new BlockingCollection<(double, byte[])>(24);
			Stream pipe = _process.StandardInput.BaseStream;
			_writer = new Thread(() => Write(pipe)) { IsBackground = true };
			_writer.Start();
			_capturing = true;
			StartCoroutine(Capture());
		}

		private IEnumerator Capture()
		{
			WaitForEndOfFrame end = new WaitForEndOfFrame();
			while (_capturing)
			{
				yield return end;
				double time = Time.realtimeSinceStartup - _start;
				ScreenCapture.CaptureScreenshotIntoRenderTexture(_target);
				Interlocked.Increment(ref _pending);
				AsyncGPUReadback.Request(_target, 0, TextureFormat.RGBA32, request =>
				{
					if (!request.hasError)
					{
						_frames.Add((time, request.GetData<byte>().ToArray()));
					}
					Interlocked.Decrement(ref _pending);
				});
			}
		}

		private void Write(Stream pipe)
		{
			byte[] last = null;
			long emitted = 0;
			foreach ((double time, byte[] data) in _frames.GetConsumingEnumerable())
			{
				long slot = (long)Math.Round(Math.Max(0, time) * Fps);
				while (emitted < slot)
				{
					byte[] frame = last ?? data;
					pipe.Write(frame, 0, frame.Length);
					emitted++;
				}
				last = data;
			}
			if (last != null)
			{
				pipe.Write(last, 0, last.Length);
			}
			pipe.Flush();
			pipe.Close();
		}

		private IEnumerator StopRecording()
		{
			_capturing = false;
			yield return null;
			AsyncGPUReadback.WaitAllRequests();
			while (Volatile.Read(ref _pending) > 0)
			{
				yield return null;
			}
			_frames.CompleteAdding();
			_writer.Join();
			_process.WaitForExit();
			UnityEngine.Debug.Log("[ShowcaseDirector] video written: " + _record + " (" +
			                      (Time.realtimeSinceStartup - _start).ToString("0.0", CultureInfo.InvariantCulture) + " s)");
		}
	}
}
