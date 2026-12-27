using UnityEngine;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;

namespace MaxyGames.UNode.Editors {
	public class ECSComponentBrowser : EditorWindow {
		[MenuItem("Tools/uNode ECS/Component Browser", false, 100)]
		static void Open() => GetWindow<ECSComponentBrowser>("ECS Components");

		[Flags]
		enum ECSKind {
			None = 0,
			Component = 1,
			Buffer = 2,
			Shared = 4,
			Enableable = 8,
		}

		class Entry {
			public Type type;
			public ECSKind kinds;
			public Texture icon;
		}

		struct KindDef {
			public ECSKind kind;
			public string name;
		}

		static readonly KindDef[] KindDefs = {
			new KindDef() { kind = ECSKind.Component, name = "Component" },
			new KindDef() { kind = ECSKind.Buffer, name = "Buffer" },
			new KindDef() { kind = ECSKind.Shared, name = "Shared" },
			new KindDef() { kind = ECSKind.Enableable, name = "Enableable" },
		};

		const float RowHeight = 20f;
		const float IconSize = 16f;

		[NonSerialized] SearchField searchField;
		[NonSerialized] GUIStyle nameStyle;
		[NonSerialized] GUIStyle nameBoldStyle;
		[NonSerialized] GUIStyle namespaceStyle;
		[NonSerialized] GUIStyle tagStyle;
		[NonSerialized] GUIStyle emptyStyle;

		private string search = string.Empty;
		private string lastSearch;
		private Vector2 scroll;
		private Type pressedType;
		private int filterIndex;
		private bool focusedSearch;
		private int selectedIndex = -1;
		private int hoveredIndex = -1;
		private bool scrollSelected;
		private List<Entry> entries = new();
		private List<Entry> filtered = new();
		private int[] kindCounts = new int[KindDefs.Length];
		private bool initialized;

		void OnEnable() {
			wantsMouseMove = true;
			InitSearchField();
			EnsureEntries();
		}

		void InitSearchField() {
			searchField = new SearchField();
			searchField.autoSetFocusOnFindCommand = true;
			searchField.downOrUpArrowKeyPressed += MoveSelectionByArrow;
		}

		void MoveSelectionByArrow() {
			var evt = Event.current;
			if(evt != null && evt.type == EventType.KeyDown) {
				MoveSelection(evt.keyCode == KeyCode.DownArrow ? 1 : -1);
			}
		}

		void EnsureStyles() {
			if(nameStyle != null) {
				return;
			}
			nameStyle = MakeStyle(EditorStyles.label, TextAnchor.MiddleLeft);
			nameBoldStyle = new GUIStyle(nameStyle) {
				fontStyle = FontStyle.Bold,
			};
			namespaceStyle = MakeStyle(EditorStyles.miniLabel, TextAnchor.MiddleLeft);
			tagStyle = MakeStyle(EditorStyles.miniLabel, TextAnchor.MiddleRight);
			emptyStyle = new GUIStyle(EditorStyles.centeredGreyMiniLabel);
		}

		static GUIStyle MakeStyle(GUIStyle baseStyle, TextAnchor alignment) {
			return new GUIStyle(baseStyle) {
				alignment = alignment,
				clipping = TextClipping.Clip,
				richText = false,
				padding = new RectOffset(0, 0, 0, 0),
			};
		}

		void EnsureEntries() {
			if(initialized) {
				return;
			}
			initialized = true;
			var types = new HashSet<Type>();
			types.UnionWith(TypeCache.GetTypesDerivedFrom<IComponentData>());
			types.UnionWith(TypeCache.GetTypesDerivedFrom<IBufferElementData>());
			types.UnionWith(TypeCache.GetTypesDerivedFrom<ISharedComponentData>());
			types.UnionWith(TypeCache.GetTypesDerivedFrom<IEnableableComponent>());
			var fallbackIcon = uNodeEditorUtility.GetTypeIcon(typeof(TypeIcons.StructureIcon));
			entries = types
				.Where(type => type != null && !type.IsAbstract && !type.IsInterface && !type.IsGenericTypeDefinition)
				.Select(type => new Entry() { type = type, kinds = GetKinds(type) })
				.Where(entry => entry.kinds != ECSKind.None)
				.OrderBy(entry => entry.type.Name, StringComparer.OrdinalIgnoreCase)
				.ThenBy(entry => entry.type.FullName, StringComparer.OrdinalIgnoreCase)
				.ToList();
			kindCounts = new int[KindDefs.Length];
			foreach(var entry in entries) {
				entry.icon = uNodeEditorUtility.GetTypeIcon(entry.type) ?? fallbackIcon;
				for(int i = 0; i < KindDefs.Length; i++) {
					if((entry.kinds & KindDefs[i].kind) != 0) {
						kindCounts[i]++;
					}
				}
			}
			filtered = new List<Entry>(entries);
		}

		static ECSKind GetKinds(Type type) {
			var kinds = ECSKind.None;
			if(typeof(IComponentData).IsAssignableFrom(type)) {
				kinds |= ECSKind.Component;
			}
			if(typeof(IBufferElementData).IsAssignableFrom(type)) {
				kinds |= ECSKind.Buffer;
			}
			if(typeof(ISharedComponentData).IsAssignableFrom(type)) {
				kinds |= ECSKind.Shared;
			}
			if(typeof(IEnableableComponent).IsAssignableFrom(type)) {
				kinds |= ECSKind.Enableable;
			}
			return kinds;
		}

		static string GetKindTag(ECSKind kinds) {
			return string.Join(", ", KindDefs.Where(def => (kinds & def.kind) != 0).Select(def => def.name));
		}

		string[] GetFilterLabels() {
			var labels = new string[KindDefs.Length + 1];
			labels[0] = $"All ({entries.Count})";
			for(int i = 0; i < KindDefs.Length; i++) {
				labels[i + 1] = KindDefs[i].name;
			}
			return labels;
		}

		void RebuildFiltered() {
			var kind = filterIndex > 0 ? KindDefs[filterIndex - 1].kind : ECSKind.None;
			var tokens = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			filtered.Clear();
			foreach(var entry in entries) {
				if(kind != ECSKind.None && (entry.kinds & kind) == 0) {
					continue;
				}
				if(!tokens.All(token => entry.type.FullName.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)) {
					continue;
				}
				filtered.Add(entry);
			}
			if(selectedIndex >= filtered.Count) {
				selectedIndex = filtered.Count - 1;
			}
		}

		void MoveSelection(int delta) {
			int count = filtered.Count;
			if(count == 0) {
				selectedIndex = -1;
				return;
			}
			if(selectedIndex < 0) {
				selectedIndex = delta > 0 ? 0 : count - 1;
			}
			else {
				selectedIndex = Mathf.Clamp(selectedIndex + delta, 0, count - 1);
			}
			scrollSelected = true;
			Repaint();
		}

		void OnGUI() {
			EnsureEntries();
			EnsureStyles();

			using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar)) {
				if(!focusedSearch && Event.current.type == EventType.Repaint) {
					focusedSearch = true;
					searchField.SetFocus();
				}
				search = searchField.OnToolbarGUI(search);
			}
			if(search != lastSearch) {
				lastSearch = search;
				selectedIndex = -1;
				scroll = Vector2.zero;
				Repaint();
			}

			using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar)) {
				int newFilterIndex = GUILayout.Toolbar(filterIndex, GetFilterLabels(), EditorStyles.toolbarButton);
				if(newFilterIndex != filterIndex) {
					filterIndex = newFilterIndex;
					selectedIndex = -1;
					scroll = Vector2.zero;
				}
				GUILayout.FlexibleSpace();
				GUILayout.Label($"{filtered.Count} / {entries.Count}", EditorStyles.miniLabel);
			}

			RebuildFiltered();

			var evt = Event.current;
			if(evt.type == EventType.KeyDown && !searchField.HasFocus()) {
				if(evt.keyCode == KeyCode.DownArrow || evt.keyCode == KeyCode.UpArrow) {
					MoveSelection(evt.keyCode == KeyCode.DownArrow ? 1 : -1);
					evt.Use();
				}
				else if(evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) {
					if(selectedIndex >= 0 && selectedIndex < filtered.Count) {
						SelectScript(filtered[selectedIndex].type);
						evt.Use();
					}
				}
			}
			if(evt.type == EventType.MouseUp) {
				pressedType = null;
			}
			if(evt.type == EventType.MouseLeaveWindow && hoveredIndex != -1) {
				hoveredIndex = -1;
				Repaint();
			}

			Rect scrollRect = GUILayoutUtility.GetRect(0, 100000, 0, 100000);
			if(filtered.Count == 0) {
				GUI.Label(scrollRect, new GUIContent("No ECS types match your filter."), emptyStyle);
				return;
			}

			if(scrollSelected && selectedIndex >= 0) {
				scrollSelected = false;
				float rowTop = selectedIndex * RowHeight;
				if(rowTop < scroll.y) {
					scroll.y = rowTop;
				}
				else if(rowTop + RowHeight > scroll.y + scrollRect.height) {
					scroll.y = rowTop + RowHeight - scrollRect.height;
				}
			}

			float contentWidth = Mathf.Max(scrollRect.width - 16, 100);
			Rect contentRect = new Rect(0, 0, contentWidth, filtered.Count * RowHeight);
			scroll = GUI.BeginScrollView(scrollRect, scroll, contentRect, false, true, GUIStyle.none, GUI.skin.verticalScrollbar);
			int first = Mathf.Max(0, Mathf.FloorToInt(scroll.y / RowHeight));
			int last = Mathf.Min(filtered.Count - 1, Mathf.CeilToInt((scroll.y + scrollRect.height) / RowHeight));
			for(int i = first; i <= last; i++) {
				DrawRow(i, new Rect(0, i * RowHeight, contentWidth, RowHeight));
			}
			GUI.EndScrollView();
		}

		void DrawRow(int index, Rect rect) {
			var entry = filtered[index];
			var evt = Event.current;
			bool inside = rect.Contains(evt.mousePosition);

			if(evt.type == EventType.MouseMove) {
				if(inside != (hoveredIndex == index)) {
					hoveredIndex = inside ? index : -1;
					Repaint();
				}
				return;
			}
			if(evt.type == EventType.MouseDown && inside && evt.button == 0) {
				selectedIndex = index;
				if(evt.clickCount == 2) {
					SelectScript(entry.type);
				}
				else {
					pressedType = entry.type;
				}
				evt.Use();
				Repaint();
				return;
			}
			if(evt.type == EventType.MouseDrag && pressedType == entry.type) {
				pressedType = null;
				selectedIndex = index;
				uNodeEditorUtility.StartCustomDrag(entry.type);
				evt.Use();
				Repaint();
				return;
			}
			if(evt.type == EventType.ContextClick && inside) {
				selectedIndex = index;
				ShowContextMenu(entry.type);
				evt.Use();
				Repaint();
				return;
			}

			if(evt.type != EventType.Repaint) {
				return;
			}

			bool selected = index == selectedIndex;
			bool hovered = index == hoveredIndex;
			(index % 2 == 0 ? uNodeGUIStyle.itemBackground : uNodeGUIStyle.itemBackground2)
				.Draw(rect, GUIContent.none, false, false, false, false);
			if(selected) {
				EditorGUI.DrawRect(rect, new Color(0.24f, 0.48f, 0.90f, 0.5f));
			}
			else if(hovered) {
				EditorGUI.DrawRect(rect, EditorGUIUtility.isProSkin
					? new Color(1f, 1f, 1f, 0.07f)
					: new Color(0f, 0f, 0f, 0.06f));
			}

			float x = rect.x + 4;
			Rect iconRect = new Rect(x, rect.y + (rect.height - IconSize) * 0.5f, IconSize, IconSize);
			if(entry.icon != null) {
				GUI.DrawTexture(iconRect, entry.icon, ScaleMode.ScaleToFit, true);
			}
			x += IconSize + 5;

			float tagsLeft = DrawKindTags(rect, entry.kinds);
			float labelWidth = Mathf.Max(0, tagsLeft - x - 4);

			var tooltip = entry.type.FullName + "\n" + GetKindTag(entry.kinds);
			var nameContent = new GUIContent(entry.type.Name, tooltip);
			var style = selected ? nameBoldStyle : nameStyle;
			float nameWidth = Mathf.Min(style.CalcSize(nameContent).x, labelWidth);
			var nameRect = new Rect(x, rect.y, nameWidth, rect.height);
			GUI.Label(nameRect, nameContent, style);

			var ns = entry.type.Namespace;
			if(!string.IsNullOrEmpty(ns) && labelWidth - nameWidth > 30) {
				var nsRect = new Rect(x + nameWidth + 6, rect.y, labelWidth - nameWidth - 6, rect.height);
				GUI.Label(nsRect, new GUIContent(ns, tooltip), namespaceStyle);
			}
		}

		float DrawKindTags(Rect rect, ECSKind kinds) {
			float right = rect.xMax - 6;
			for(int i = KindDefs.Length - 1; i >= 0; i--) {
				if((kinds & KindDefs[i].kind) == 0) {
					continue;
				}
				var content = new GUIContent(KindDefs[i].name);
				float width = tagStyle.CalcSize(content).x;
				var tagRect = new Rect(right - width, rect.y, width, rect.height);
				var oldColor = GUI.color;
				GUI.color = GetKindColor(KindDefs[i].kind);
				GUI.Label(tagRect, content, tagStyle);
				GUI.color = oldColor;
				right -= width + 8;
			}
			return right;
		}

		static Color GetKindColor(ECSKind kind) {
			bool pro = EditorGUIUtility.isProSkin;
			switch(kind) {
				case ECSKind.Component:
					return pro ? new Color(0.55f, 0.75f, 1f) : new Color(0.15f, 0.4f, 0.75f);
				case ECSKind.Buffer:
					return pro ? new Color(1f, 0.72f, 0.42f) : new Color(0.72f, 0.38f, 0.05f);
				case ECSKind.Shared:
					return pro ? new Color(0.48f, 0.86f, 0.58f) : new Color(0.1f, 0.5f, 0.25f);
				case ECSKind.Enableable:
					return pro ? new Color(0.85f, 0.62f, 1f) : new Color(0.48f, 0.2f, 0.72f);
				default:
					return Color.white;
			}
		}

		void ShowContextMenu(Type type) {
			var menu = new GenericMenu();
			menu.AddItem(new GUIContent("Copy Full Type Name"), false, () => CopyTypeName(type));
			menu.AddItem(new GUIContent("Select Script"), false, () => SelectScript(type));
			menu.ShowAsContext();
		}

		void CopyTypeName(Type type) {
			EditorGUIUtility.systemCopyBuffer = type.FullName;
			ShowNotification(new GUIContent("Copied: " + type.FullName));
		}

		static void SelectScript(Type type) {
			var script = uNodeEditorUtility.GetMonoScript(type);
			if(script != null) {
				Selection.activeObject = script;
				EditorGUIUtility.PingObject(script);
			}
			else {
				Debug.LogWarning("No script asset found for type: " + type.FullName);
			}
		}
	}
}
