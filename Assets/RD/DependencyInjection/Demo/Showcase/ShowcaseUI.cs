using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Demo
{
	/// <summary>Small factory and animation helpers that keep the page code readable.</summary>
	internal static class ShowcaseUI
	{
		private const long LeaveMilliseconds = 220;

		public static readonly Color Background = new(0.059f, 0.071f, 0.133f);
		public static readonly Color Singleton = new(0.337f, 0.612f, 0.961f);
		public static readonly Color Scoped = new(0.298f, 0.761f, 0.502f);
		public static readonly Color Transient = new(0.941f, 0.627f, 0.275f);
		public static readonly Color Accent = new(0.925f, 0.408f, 0.243f);
		public static readonly Color Violet = new(0.486f, 0.361f, 1f);
		public static readonly Color Pink = new(1f, 0.361f, 0.478f);
		public static readonly Color Cyan = new(0.224f, 0.776f, 0.957f);

		private static readonly Color[] InstancePalette =
		{
			new(0.337f, 0.612f, 0.961f), new(0.298f, 0.761f, 0.502f), new(0.941f, 0.627f, 0.275f),
			new(0.486f, 0.361f, 1f), new(1f, 0.361f, 0.478f), new(0.224f, 0.776f, 0.957f),
			new(0.98f, 0.85f, 0.3f), new(0.75f, 0.5f, 0.95f), new(0.4f, 0.9f, 0.85f),
		};

		public static VisualElement Box(params string[] classes)
		{
			VisualElement element = new VisualElement();
			foreach (string name in classes)
			{
				element.AddToClassList(name);
			}
			return element;
		}

		public static Label Text(string text, params string[] classes)
		{
			Label label = new Label(text);
			foreach (string name in classes)
			{
				label.AddToClassList(name);
			}
			return label;
		}

		public static Button Button(string text, Action onClick, params string[] classes)
		{
			Button button = new Button(onClick) { text = text };
			button.AddToClassList("btn");
			foreach (string name in classes)
			{
				button.AddToClassList(name);
			}
			return button;
		}

		public static VisualElement Card(string title, params string[] classes)
		{
			VisualElement card = Box("card");
			foreach (string name in classes)
			{
				card.AddToClassList(name);
			}
			if (!string.IsNullOrEmpty(title))
			{
				card.Add(Text(title, "card-title"));
			}
			return card;
		}

		public static Label Code(string code) => Text(code, "code");

		public static Label Pill(Lifetime lifetime) => Text(lifetime.ToString(), "pill", PillClass(lifetime));

		public static string PillClass(Lifetime lifetime) => lifetime switch
		{
			Lifetime.Singleton => "pill--singleton",
			Lifetime.Scoped => "pill--scoped",
			_ => "pill--transient",
		};

		public static Color LifetimeColor(Lifetime lifetime) => lifetime switch
		{
			Lifetime.Singleton => Singleton,
			Lifetime.Scoped => Scoped,
			_ => Transient,
		};

		/// <summary>A stable colour per object, so the same instance always looks the same.</summary>
		public static Color InstanceColor(int id) => InstancePalette[(id & int.MaxValue) % InstancePalette.Length];

		/// <summary>Adds the element and lets the USS transition animate it in from the "enter" state.</summary>
		public static T Appear<T>(VisualElement parent, T element) where T : VisualElement
		{
			element.AddToClassList("anim");
			element.AddToClassList("anim--enter");
			parent.Add(element);
			element.schedule.Execute(() => element.RemoveFromClassList("anim--enter")).ExecuteLater(16);
			return element;
		}

		/// <summary>Animates the element out, then removes it from its parent.</summary>
		public static void Leave(VisualElement element)
		{
			if (element.parent == null)
			{
				return;
			}
			element.AddToClassList("anim");
			element.AddToClassList("anim--leave");
			element.SetEnabled(false);
			element.schedule.Execute(element.RemoveFromHierarchy).ExecuteLater(LeaveMilliseconds);
		}

		/// <summary>Briefly highlights the element.</summary>
		public static void Flash(VisualElement element, string modifier = "flash")
		{
			element.RemoveFromClassList(modifier);
			element.schedule.Execute(() => element.AddToClassList(modifier)).ExecuteLater(1);
			element.schedule.Execute(() => element.RemoveFromClassList(modifier)).ExecuteLater(420);
		}

		public static Texture2D Gradient(Color top, Color bottom, Color right)
		{
			const int size = 64;
			Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
			{
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear,
				hideFlags = HideFlags.HideAndDontSave,
			};
			for (int y = 0; y < size; y++)
			{
				for (int x = 0; x < size; x++)
				{
					Color vertical = Color.Lerp(bottom, top, y / (size - 1f));
					texture.SetPixel(x, y, Color.Lerp(vertical, right, x / (size - 1f) * 0.35f));
				}
			}
			texture.Apply();
			return texture;
		}
	}
}
