using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Object = UnityEngine.Object;
using Unity.Entities;
using Unity.Collections;
using MaxyGames.UNode.Nodes;

namespace MaxyGames.UNode.Editors.Analyzer {
    class EntitiesAnalyzer : GraphAnalyzer {

		public override bool IsValidAnalyzerForGraph(Type graphType) {
			return graphType == typeof(ECSGraph);
		}

		public override bool IsValidAnalyzerForNode(Type nodeType) {
			return nodeType == typeof(MultipurposeNode)
				|| nodeType == typeof(EntitiesForeach)
				|| nodeType == typeof(GetComponent)
				|| nodeType == typeof(GetBuffer)
				|| nodeType == typeof(SetBuffer)
				|| nodeType == typeof(AddBuffer)
				|| nodeType == typeof(HasBuffer)
				|| nodeType == typeof(AddComponent)
				|| nodeType == typeof(RemoveComponent)
				|| nodeType == typeof(HasComponent)
				|| nodeType == typeof(GetSingleton)
				|| nodeType == typeof(GetSingletonRW)
				|| nodeType == typeof(SetSingleton)
				|| nodeType == typeof(IsComponentEnabled)
				|| nodeType == typeof(SetComponentEnabled);
		}

		public override void CheckGraphErrors(ErrorAnalyzer analyzer, IGraph graph) {
			var ecsGraph = graph as ECSGraph;
			if(ecsGraph == null) return;
			var graphData = ecsGraph.GraphData;
			if(graphData == null) return;

			// Warn for systems without any event graph.
			bool hasEvent = graphData.mainGraphContainer.GetObjectsInChildren().Any(e => e is NodeObject n && n.node is BaseECSEvent);
			if(hasEvent == false) {
				analyzer.RegisterWarning(graphData, "ECS system has no event nodes (Create, Update or Destroy).");
			}

			// Field and variable rules.
			bool isISystem = ecsGraph.IsISystem;
			foreach(var variable in ecsGraph.GetVariables()) {
				if(variable == null) continue;
				var type = variable.type;
				if(type == null) continue;
				bool isManaged = !type.IsValueType || !ECSGraphUtility.IsFullyUnmanaged(type);
				if(isManaged) {
					string message = $"Managed type '{type.PrettyName()}' on '{variable.name}' is not allowed in an ECS system. Use an unmanaged value type.";
					if(isISystem) {
						analyzer.RegisterError(variable, message);
					}
					else {
						analyzer.RegisterWarning(variable, message);
					}
				}
				else if(isISystem && ecsGraph.burstCompile) {
					analyzer.RegisterWarning(variable, $"Field '{variable.name}' has type '{type.PrettyName()}' which is not blittable. Burst compilation may fail for this system.");
				}
			}

			// Job variables must be unmanaged.
			foreach(var job in graphData.mainGraphContainer.GetObjectsInChildren<BaseJobContainer>()) {
				foreach(var data in job.variableDatas) {
					if(data == null || data.type == null) continue;
					var type = data.type.type;
					if(type == null) continue;
					if(!type.IsValueType || !ECSGraphUtility.IsFullyUnmanaged(type)) {
						analyzer.RegisterError(job, $"Managed type '{type.PrettyName()}' in job variable '{data.name}' is not allowed in an ECS job.");
					}
				}
			}
		}

		public override void CheckNodeErrors(ErrorAnalyzer analyzer, Node node) {
			//Skip when graph is macro graph
			if(node.nodeObject.graphContainer is IMacroGraph) return;

			if(node is MultipurposeNode mNode) {
				if(mNode.target.isAssigned == false) return;
				var members = mNode.target.GetMembers(false);
				if(members == null || members.Length == 0) return;
				if(mNode.target.startType == typeof(SystemAPI)) {
					if(IsSystemGraph(node.nodeObject.graphContainer) == false) {
						analyzer.RegisterError(node, "SystemAPI member use is not permitted outside of a system type (SystemBase or ISystem)");
					}
					else {
						var job = node.nodeObject.GetNodeInParent<BaseJobContainer>();
						if(job != null) {
							analyzer.RegisterError(node, "SystemAPI member use is not permitted inside a job. Use a component lookup, a type handle or an EntityCommandBuffer instead.");
						}
						var container = node.nodeObject.GetNodeInParent<NodeContainer>();
						if(container is Function function && function.modifier.Static) {
							analyzer.RegisterError(node, "SystemAPI member use is not permitted in a static function");
						}
					}
				}
				return;
			}

			if(node is EntitiesForeach foreachNode) {
				if(foreachNode.datas.Count == 0) {
					analyzer.RegisterError(node, "Query has no component type.");
				}
				return;
			}

			if(node is GetComponent getComponent) {
				CheckTypedNode(analyzer, node, getComponent.type, typeof(IComponentData), "Component");
			}
			else if(node is GetBuffer getBuffer) {
				CheckTypedNode(analyzer, node, getBuffer.type, typeof(IBufferElementData), "Buffer element");
			}
			else if(node is SetBuffer setBuffer) {
				CheckTypedNode(analyzer, node, setBuffer.type, typeof(IBufferElementData), "Buffer element");
			}
			else if(node is AddBuffer addBuffer) {
				CheckTypedNode(analyzer, node, addBuffer.type, typeof(IBufferElementData), "Buffer element");
			}
			else if(node is HasBuffer hasBuffer) {
				CheckTypedNode(analyzer, node, hasBuffer.type, typeof(IBufferElementData), "Buffer element");
			}
			else if(node is AddComponent addComponent) {
				CheckTypedNode(analyzer, node, addComponent.type, typeof(IComponentData), "Component");
			}
			else if(node is RemoveComponent removeComponent) {
				CheckTypedNode(analyzer, node, removeComponent.type, typeof(IComponentData), "Component");
			}
			else if(node is HasComponent hasComponent) {
				CheckTypedNode(analyzer, node, hasComponent.type, typeof(IComponentData), "Component");
			}
			else if(node is GetSingleton getSingleton) {
				CheckTypedNode(analyzer, node, getSingleton.type, typeof(IComponentData), "Singleton component");
			}
			else if(node is GetSingletonRW getSingletonRW) {
				CheckTypedNode(analyzer, node, getSingletonRW.type, typeof(IComponentData), "Singleton component");
			}
			else if(node is SetSingleton setSingleton) {
				CheckTypedNode(analyzer, node, setSingleton.type, typeof(IComponentData), "Singleton component");
			}
			else if(node is IsComponentEnabled isComponentEnabled) {
				CheckTypedNode(analyzer, node, isComponentEnabled.type, typeof(IEnableableComponent), "Enableable component");
			}
			else if(node is SetComponentEnabled setComponentEnabled) {
				CheckTypedNode(analyzer, node, setComponentEnabled.type, typeof(IEnableableComponent), "Enableable component");
			}
		}

		static void CheckTypedNode(ErrorAnalyzer analyzer, Node node, SerializedType type, Type requiredInterface, string kind) {
			if(type == null || type.type == null) {
				analyzer.RegisterError(node, kind + " type is not assigned.");
				return;
			}
			if(type.type.IsInterface || type.type.IsAbstract) {
				analyzer.RegisterError(node, $"{kind} type '{type.prettyName}' must be a concrete type.");
				return;
			}
			if(requiredInterface.IsAssignableFrom(type.type) == false) {
				analyzer.RegisterError(node, $"{kind} type '{type.prettyName}' must implement {requiredInterface.Name}.");
			}
		}

		private bool IsSystemGraph(IGraph graph) {
			if(graph is ECSGraph) return true;
			var inheritType = graph.GetGraphInheritType();
			if(inheritType != null) {
				if(inheritType == typeof(ValueType)) {
					if(graph is IInterfaceSystem interfaceSystem) {
						return interfaceSystem.Interfaces.Any(t => t == typeof(ISystem));
					}
				}
				else {
					return inheritType.IsCastableTo(typeof(SystemBase));
				}
			}
			return false;
		}
	}
}
