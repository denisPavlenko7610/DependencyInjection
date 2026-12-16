using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Editor
{
	internal static class DiagnosticsFormat
	{
		private const string StyleFile = "ScopeWindow.uss";

		/// <summary>Loads the shared style sheet that lives next to the editor scripts, wherever the package is installed.</summary>
		internal static void ApplyStyle(VisualElement root, ScriptableObject owner)
		{
			string script = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(owner));
			if (!string.IsNullOrEmpty(script))
			{
				string path = Path.Combine(Path.GetDirectoryName(script) ?? string.Empty, StyleFile).Replace('\\', '/');
				StyleSheet style = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
				if (style != null)
				{
					root.styleSheets.Add(style);
				}
			}
			root.AddToClassList("rd-root");
			root.EnableInClassList("rd-light", !EditorGUIUtility.isProSkin);
		}

		internal static string TypeName(Type type)
		{
			if (type == null)
			{
				return "null";
			}
			if (type.IsArray)
			{
				return TypeName(type.GetElementType()) + "[]";
			}
			string name = type.Name;
			if (!type.IsGenericType)
			{
				return type.IsNested && !type.IsGenericParameter ? $"{TypeName(type.DeclaringType)}.{name}" : name;
			}
			int tick = name.IndexOf('`');
			if (tick >= 0)
			{
				name = name.Substring(0, tick);
			}
			Type[] arguments = type.GetGenericArguments();
			return type.IsGenericTypeDefinition
				? $"{name}<{new string(',', arguments.Length - 1)}>"
				: $"{name}<{string.Join(", ", arguments.Select(TypeName))}>";
		}

		internal static string Key(object key) => key is string text ? $"\"{text}\"" : key?.ToString() ?? string.Empty;

		internal static string LifetimeClass(Lifetime lifetime) => lifetime switch
		{
			Lifetime.Singleton => "rd-badge--singleton",
			Lifetime.Scoped => "rd-badge--scoped",
			_ => "rd-badge--transient",
		};

		internal static string SourceLabel(RegistrationSource source) => source switch
		{
			RegistrationSource.Factory => "Factory",
			RegistrationSource.Generated => "Generated",
			RegistrationSource.Instance => "Instance",
			RegistrationSource.Component => "Component",
			RegistrationSource.UnityFactory => "New object",
			_ => null,
		};

		internal static Label Badge(string text, string modifier, string tooltip = null)
		{
			Label badge = new Label(text) { tooltip = tooltip };
			badge.AddToClassList("rd-badge");
			if (modifier != null)
			{
				badge.AddToClassList(modifier);
			}
			return badge;
		}

		internal static VisualElement Stat(string value, string caption)
		{
			VisualElement stat = new VisualElement();
			stat.AddToClassList("rd-stat");
			Label number = new Label(value);
			number.AddToClassList("rd-stat__value");
			Label label = new Label(caption);
			label.AddToClassList("rd-stat__caption");
			stat.Add(number);
			stat.Add(label);
			return stat;
		}
	}
}
