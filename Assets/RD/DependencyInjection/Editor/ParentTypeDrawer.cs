using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Editor
{
	[CustomPropertyDrawer(typeof(ParentTypeAttribute))]
	internal sealed class ParentTypeDrawer : PropertyDrawer
	{
		private const string None = "None";

		public override VisualElement CreatePropertyGUI(SerializedProperty property)
		{
			List<string> choices = new List<string> { None };
			Dictionary<string, string> values = new Dictionary<string, string> { [None] = string.Empty };
			Dictionary<string, string> labels = new Dictionary<string, string> { [string.Empty] = None };
			foreach (Type type in TypeCache.GetTypesDerivedFrom<LifetimeScope>())
			{
				if (type.IsAbstract || type.IsGenericTypeDefinition)
				{
					continue;
				}
				string value = $"{type.FullName}, {type.Assembly.GetName().Name}";
				string label = type.FullName?.Replace('.', '/') ?? type.Name;
				choices.Add(label);
				values[label] = value;
				labels[value] = label;
			}
			choices.Sort(1, choices.Count - 1, StringComparer.Ordinal);

			string current = property.stringValue ?? string.Empty;
			if (!labels.TryGetValue(current, out string selected))
			{
				selected = $"Missing: {current}";
				choices.Add(selected);
				values[selected] = current;
			}

			DropdownField field = new DropdownField(property.displayName, choices, selected)
			{
				tooltip = property.tooltip,
			};
			field.AddToClassList(BaseField<string>.alignedFieldUssClassName);
			field.RegisterValueChangedCallback(change =>
			{
				property.stringValue = values[change.newValue];
				property.serializedObject.ApplyModifiedProperties();
			});
			return field;
		}
	}
}
