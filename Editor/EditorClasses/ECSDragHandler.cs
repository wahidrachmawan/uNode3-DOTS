using UnityEngine;
using System;
using System.Collections.Generic;
using MaxyGames.UNode.Nodes;
using UnityEngine.UIElements;
using UnityEditor;
using Unity.Entities;
using System.Linq;
using System.Reflection;
using UnityEngine.Events;

namespace MaxyGames.UNode.Editors {
    class DragHandlerForBaseJobContainer : DragHandlerMenu {
		public override int order => int.MinValue;

		public override IEnumerable<DropdownMenuItem> GetMenuItems(DragHandlerData data) {
			if(data is DragHandlerDataForGraphElement d) {
				var draggedObj = d.draggedValue as BaseJobContainer;

				IEnumerable<DropdownMenuItem> DoAction(UGraphElement obj, string path = "") {
					yield return new DropdownMenuAction($"{path}Create Run", evt => {
						NodeEditorUtility.AddNewNode<JobEntityExecutor>(d.graphData, obj.name, null, d.mousePositionOnCanvas, n => {
							n.runWith = JobEntityExecutor.RunWith.Run;
							n.ReferenceNode = draggedObj;
							//For refreshing the graph editor
							uNodeGUIUtility.GUIChanged(draggedObj.GetUnityObject(), UIChangeType.Important);
						});
						d.graphEditor.Refresh();
					}, DropdownMenuAction.AlwaysEnabled);
					yield return new DropdownMenuAction($"{path}Create Schedule", evt => {
						NodeEditorUtility.AddNewNode<JobEntityExecutor>(d.graphData, obj.name, null, d.mousePositionOnCanvas, n => {
							n.runWith = JobEntityExecutor.RunWith.Schedule;
							n.ReferenceNode = draggedObj;
							//For refreshing the graph editor
							uNodeGUIUtility.GUIChanged(draggedObj.GetUnityObject(), UIChangeType.Important);
						});
						d.graphEditor.Refresh();
						d.graphEditor.Refresh();
					}, DropdownMenuAction.AlwaysEnabled);
					yield return new DropdownMenuAction($"{path}Create ScheduleParallel", evt => {
						NodeEditorUtility.AddNewNode<JobEntityExecutor>(d.graphData, obj.name, null, d.mousePositionOnCanvas, n => {
							n.runWith = JobEntityExecutor.RunWith.ScheduleParallel;
							n.ReferenceNode = draggedObj;
							//For refreshing the graph editor
							uNodeGUIUtility.GUIChanged(draggedObj.GetUnityObject(), UIChangeType.Important);
						});
						d.graphEditor.Refresh();
					}, DropdownMenuAction.AlwaysEnabled);
				}
				foreach(var v in DoAction(draggedObj)) {
					yield return v;
				}
			}
			yield break;
		}

		public override bool IsValid(DragHandlerData data) {
			if(data is DragHandlerDataForGraphElement d) {
				return d.draggedValue is BaseJobContainer && d.graphData.IsValidScope(NodeScope.ECSGraph);
			}
			return false;
		}
	}

	class DragHandlerForECSComponent : DragHandlerMenu {
		public override int order => int.MinValue;

		static Type GetDraggedType(DragHandlerData data) {
			if(data.draggedValue is Type type) {
				return type;
			}
			if(data.draggedValue is MonoScript script) {
				return script.GetClass();
			}
			return null;
		}

		static bool IsComponentType(Type type) {
			if(type == null || type.IsAbstract || type.IsGenericTypeDefinition) {
				return false;
			}
			return typeof(IComponentData).IsAssignableFrom(type)
				|| typeof(IBufferElementData).IsAssignableFrom(type)
				|| typeof(ISharedComponentData).IsAssignableFrom(type)
				|| typeof(IEnableableComponent).IsAssignableFrom(type);
		}

		static bool IsComponentData(Type type) => typeof(IComponentData).IsAssignableFrom(type);
		static bool IsBuffer(Type type) => typeof(IBufferElementData).IsAssignableFrom(type);
		static bool IsSharedComponent(Type type) => typeof(ISharedComponentData).IsAssignableFrom(type);
		static bool IsEnableable(Type type) => typeof(IEnableableComponent).IsAssignableFrom(type);

		static DropdownMenuItem CreateItem<T>(string name, DragHandlerDataForGraphElement d, Type componentType, Action<T> setup) where T : Node {
			return new DropdownMenuAction(name, evt => {
				NodeEditorUtility.AddNewNode<T>(d.graphData, name, d.mousePositionOnCanvas, n => {
					setup(n);
				});
				d.graphEditor.Refresh();
			}, DropdownMenuAction.AlwaysEnabled);
		}

		public override bool IsValid(DragHandlerData data) {
			if(data is DragHandlerDataForGraphElement d) {
				return IsComponentType(GetDraggedType(d)) && d.graphData.IsValidScope(NodeScope.ECSGraph);
			}
			return false;
		}

		public override IEnumerable<DropdownMenuItem> GetMenuItems(DragHandlerData data) {
			if(!(data is DragHandlerDataForGraphElement d)) {
				yield break;
			}
			var componentType = GetDraggedType(d);
			if(!IsComponentType(componentType)) {
				yield break;
			}
			if(IsComponentData(componentType)) {
				yield return CreateItem<GetComponent>("Get Component", d, componentType, n => {
					n.type = componentType;
					n.Register();
				});
				if(componentType.IsValueType) {
					yield return CreateItem<SetComponent>("Set Component", d, componentType, n => {
						n.component.AssignToDefault(MemberData.CreateValueFromType(componentType));
					});
				}
			}
			if(IsBuffer(componentType)) {
				yield return CreateItem<GetBuffer>("Get Buffer", d, componentType, n => {
					n.type = componentType;
					n.Register();
				});
				yield return CreateItem<SetBuffer>("Set Buffer", d, componentType, n => {
					n.type = componentType;
					n.Register();
				});
				yield return CreateItem<AddBuffer>("Add Buffer", d, componentType, n => {
					n.type = componentType;
					n.Register();
				});
				yield return CreateItem<HasBuffer>("Has Buffer", d, componentType, n => {
					n.type = componentType;
					n.Register();
				});
			}
			if(IsComponentData(componentType) || IsSharedComponent(componentType)) {
				yield return CreateItem<AddComponent>("Add Component", d, componentType, n => {
					n.type = componentType;
					n.Register();
				});
			}
			if(IsComponentData(componentType) || IsSharedComponent(componentType)) {
				yield return CreateItem<RemoveComponent>("Remove Component", d, componentType, n => {
					n.type = componentType;
					n.Register();
				});
			}
			if(IsComponentData(componentType)) {
				yield return CreateItem<HasComponent>("Has Component", d, componentType, n => {
					n.type = componentType;
					n.Register();
				});
			}
			if(IsEnableable(componentType)) {
				yield return CreateItem<IsComponentEnabled>("Is Component Enabled", d, componentType, n => {
					n.type = componentType;
					n.Register();
				});
				yield return CreateItem<SetComponentEnabled>("Set Component Enabled", d, componentType, n => {
					n.type = componentType;
					n.Register();
				});
			}
		}
	}
}