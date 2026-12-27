using System;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Unity.Entities;

namespace MaxyGames.UNode.Editors.Control {
    public class DefaultCommandBufferFieldControl : FieldControl {
		public override bool IsValidControl(Type type, bool layouted) {
			return type == typeof(DefaultCommandBufferData);
		}

		public override void Draw(Rect position, GUIContent label, object value, Type type, Action<object> onChanged, EditValueSettings settings) {
			EditorGUI.BeginChangeCheck();
			if(value == null) {
				value = default(DefaultCommandBufferData);
				GUI.changed = true;
			}
			var data = (DefaultCommandBufferData)value;
			var popupRect = position;
			if(data.kind == DefaultCommandBufferType.Custom) {
				popupRect.width = position.width * 0.5f;
			}
			data.kind = (DefaultCommandBufferType)EditorGUI.EnumPopup(popupRect, label, data.kind);
			if(data.kind == DefaultCommandBufferType.Custom) {
				var types = GetCustomTypes();
				var typeRect = position;
				typeRect.x += popupRect.width;
				typeRect.width -= popupRect.width;
				var current = data.type?.type;
				int index = current != null ? types.IndexOf(current) : -1;
				var labels = new string[types.Count];
				for(int i = 0; i < types.Count; i++) {
					labels[i] = types[i].PrettyName();
				}
				if(labels.Length == 0) {
					EditorGUI.LabelField(typeRect, "No IECBSingleton type found");
				}
				else {
					int newIndex = EditorGUI.Popup(typeRect, index, labels);
					if(newIndex >= 0 && newIndex < types.Count && newIndex != index) {
						data.type = types[newIndex];
						GUI.changed = true;
					}
				}
			}
			if(EditorGUI.EndChangeCheck()) {
				onChanged(data);
			}
		}

		static List<Type> m_customTypes;
		static List<Type> GetCustomTypes() {
			if(m_customTypes == null) {
				m_customTypes = new List<Type>();
				foreach(var type in TypeCache.GetTypesDerivedFrom<IECBSingleton>()) {
					if(type == null || type.IsAbstract || type.IsInterface || !type.IsValueType) continue;
					m_customTypes.Add(type);
				}
				m_customTypes.Sort((a, b) => string.CompareOrdinal(a.FullName, b.FullName));
			}
			return m_customTypes;
		}
	}
}