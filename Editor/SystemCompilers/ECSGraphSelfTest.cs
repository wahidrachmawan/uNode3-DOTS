#if UNODE_DEV
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using UnityEditor;
using UnityEngine;
using MaxyGames.UNode;
using MaxyGames.UNode.Editors;
using MaxyGames.UNode.Nodes;
using MaxyGames.Behaviors;
using MaxyGames.Behaviors.Nodes;

namespace MaxyGames.UNode.Editors {
	/// <summary>
	/// Generates, compiles and validates temporary DOTS graphs to catch codegen bugs.
	/// </summary>
	public static class ECSGraphSelfTest {
		const string TempFolder = "Assets/uNodeECSSelfTest";

		public static void Run() {
			if(SystemCompiler.state == ECSSystemCompileState.Compiling) {
				EditorUtility.DisplayDialog("ECS Self-Test", "An ECS compile is already running. Wait for it to finish, then run the self-test again.", "OK");
				return;
			}
			if(AssetDatabase.IsValidFolder(TempFolder)) {
				AssetDatabase.DeleteAsset(TempFolder);
			}
			AssetDatabase.CreateFolder("Assets", "uNodeECSSelfTest");
			try {
				var graphs = new List<UnityEngine.Object>();
				graphs.Add(CreateEmptySystem());
				graphs.Add(CreateSystemBaseWithEvents());
				graphs.Add(CreateForeachSystem());
				graphs.Add(CreateBehaviorGraph());
				AssetDatabase.SaveAssets();
				AssetDatabase.Refresh();
				string report = string.Join("\n", graphs.Select(g => AssetDatabase.GetAssetPath(g)));
				Debug.Log("ECS self-test: compiling temporary graphs:\n" + report);
				EditorApplication.delayCall += () => {
					SystemCompiler.GenerateAndCompileGraphs(graphs.ToArray(), success => {
						string message;
						if(success) {
							message = "ECS self-test passed.\nCreated, generated and compiled " + graphs.Count + " temporary graphs with 0 errors.";
							Debug.Log("ECS self-test passed.");
						}
						else {
							var result = SystemCompiler.lastResult;
							string details = result != null ? string.Join("\n", result.messages.Where(m => m != null && !m.isWarning).Select(m => m.ToDisplayString()).Take(10)) : string.Empty;
							message = "ECS self-test failed.\n" + details;
							Debug.LogError("ECS self-test failed.\n" + details);
						}
						Cleanup();
						EditorUtility.DisplayDialog("ECS Self-Test", message, "OK");
						// Restore the real assembly after the temporary graphs are removed.
						EditorApplication.delayCall += () => {
							if(SystemCompiler.state != ECSSystemCompileState.Compiling) {
								SystemCompiler.GenerateAndCompileGraphs();
							}
						};
					});
				};
			}
			catch(Exception ex) {
				Cleanup();
				Debug.LogException(ex);
				EditorUtility.DisplayDialog("ECS Self-Test", "ECS self-test failed to create temporary graphs:\n" + ex.Message, "OK");
			}
		}

		static void Cleanup() {
			if(AssetDatabase.IsValidFolder(TempFolder)) {
				AssetDatabase.DeleteAsset(TempFolder);
			}
			AssetDatabase.Refresh();
		}

		static ECSGraph SaveGraph(ECSGraph graph, string fileName) {
			graph.name = fileName;
			graph.@namespace = "uNodeSelfTest";
			AssetDatabase.CreateAsset(graph, TempFolder + "/" + fileName + ".asset");
			return graph;
		}

		static ECSGraph CreateEmptySystem() {
			var graph = ScriptableObject.CreateInstance<ECSGraph>();
			graph.inheritType = typeof(ValueType);
			var update = new NodeObject(new OnSystemUpdate()) { position = new Rect(0, 0, 0, 0) };
			graph.GraphData.mainGraphContainer.AddChild(update);
			update.EnsureRegistered();
			return SaveGraph(graph, "SelfTest_EmptySystem");
		}

		static ECSGraph CreateSystemBaseWithEvents() {
			var graph = ScriptableObject.CreateInstance<ECSGraph>();
			graph.inheritType = typeof(SystemBase);
			graph.GraphData.mainGraphContainer.AddChild(new NodeObject(new OnSystemCreate()) { position = new Rect(0, 0, 0, 0) });
			graph.GraphData.mainGraphContainer.AddChild(new NodeObject(new OnSystemUpdate()) { position = new Rect(220, 0, 0, 0) });
			graph.GraphData.mainGraphContainer.AddChild(new NodeObject(new OnSystemDestroy()) { position = new Rect(440, 0, 0, 0) });
			return SaveGraph(graph, "SelfTest_SystemBase");
		}

		static ECSGraph CreateForeachSystem() {
			var graph = ScriptableObject.CreateInstance<ECSGraph>();
			graph.inheritType = typeof(ValueType);
			var update = new NodeObject(new OnSystemUpdate()) { position = new Rect(0, 0, 0, 0) };
			graph.GraphData.mainGraphContainer.AddChild(update);
			update.EnsureRegistered();
			var foreachNode = new EntitiesForeach();
			foreachNode.datas[0].type = typeof(Prefab);
			var foreachObj = new NodeObject(foreachNode) { position = new Rect(260, 0, 0, 0) };
			graph.GraphData.mainGraphContainer.AddChild(foreachObj);
			foreachObj.EnsureRegistered();
			if(update.primaryFlowOutput != null && foreachObj.primaryFlowInput != null) {
				update.primaryFlowOutput.ConnectTo(foreachObj.primaryFlowInput);
			}
			return SaveGraph(graph, "SelfTest_Foreach");
		}

		static EntityBehaviorGraph CreateBehaviorGraph() {
			var graph = ScriptableObject.CreateInstance<EntityBehaviorGraph>();
			graph.@namespace = "uNodeSelfTest";
			graph.usingNamespaces.Add("Unity.Collections");
			var tree = new BehaviorTreeContainer() { name = "BehaviorTree" };
			graph.GraphData.eventGraphContainer.AddChild(tree);
			var start = tree.Entry?.nodeObject;
			var waitNode = new BTHighLevelLeafNode() { type = typeof(BTWaitNode) };
			var waitObj = new NodeObject(waitNode) { position = new Rect(260, 0, 0, 0) };
			waitObj.name = "Wait";
			tree.AddChild(waitObj);
			waitObj.EnsureRegistered();
			try {
				var entry = waitNode.Entry?.nodeObject;
				var port = entry != null ? entry.ValueInputs.FirstOrDefault(p => p.name == "duration") : null;
				if(port != null) {
					port.AssignToDefault(1f);
				}
			}
			catch { }
			if(start != null && start.primaryFlowOutput != null && waitObj.primaryFlowInput != null) {
				start.primaryFlowOutput.ConnectTo(waitObj.primaryFlowInput);
			}
			graph.name = "SelfTest_Behavior";
			AssetDatabase.CreateAsset(graph, TempFolder + "/SelfTest_Behavior.asset");
			return graph;
		}
	}
}
#endif
