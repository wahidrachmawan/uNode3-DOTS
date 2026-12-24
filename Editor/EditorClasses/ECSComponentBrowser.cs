using UnityEngine;
using UnityEditor;
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;

namespace MaxyGames.UNode.Editors {
	public class ECSComponentBrowser : EditorWindow {
		[MenuItem("Tools/uNode ECS/Component Browser", false, 100)]
		static void Open() => GetWindow<ECSComponentBrowser>("ECS Components");

		private string search = string.Empty;
		private Vector2 scroll;
		private Type pressedType;
		private List<Type> components = new();

		void OnEnable() {
			components = EditorReflectionUtility.GetAssemblies()
				.SelectMany(assembly => EditorReflectionUtility.GetAssemblyTypes(assembly))
				.Where(type => type != null && !type.IsAbstract && !type.IsInterface && !type.IsGenericTypeDefinition &&
					typeof(IComponentData).IsAssignableFrom(type))
				.Distinct()
				.OrderBy(type => type.Name)
				.ToList();
		}

		void OnGUI() {
			search = EditorGUILayout.TextField("Search", search);
			if(Event.current.type == EventType.MouseUp) {
				pressedType = null;
			}
			scroll = EditorGUILayout.BeginScrollView(scroll);
			foreach(var type in components) {
				if(search.Length > 0 &&
					type.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
					(type.Namespace == null || type.Namespace.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)) {
					continue;
				}
				Rect rect = GUILayoutUtility.GetRect(new GUIContent(type.FullName), EditorStyles.label);
				if(Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition)) {
					pressedType = type;
				}
				if(Event.current.type == EventType.MouseDrag && pressedType == type) {
					pressedType = null;
					uNodeEditorUtility.StartCustomDrag(type);
					Event.current.Use();
				}
				GUI.Label(rect, type.FullName);
			}
			EditorGUILayout.EndScrollView();
		}
	}
}
