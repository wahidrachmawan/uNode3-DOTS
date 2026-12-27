using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using MaxyGames.UNode;

namespace MaxyGames.UNode.Editors {
	/// <summary>
	/// Compiles ECS graphs before Play mode when any DOTS graph is newer than the compiled assembly.
	/// Controlled by the "Compile ECS Graphs Before Play" preference.
	/// </summary>
	[InitializeOnLoad]
	static class EcsAutoCompileBeforePlay {
		static bool s_allowingPlay;

		static EcsAutoCompileBeforePlay() {
			EditorApplication.playModeStateChanged += OnPlayModeChanged;
		}

		static void OnPlayModeChanged(PlayModeStateChange state) {
			if(state != PlayModeStateChange.ExitingEditMode) {
				if(state == PlayModeStateChange.EnteredPlayMode || state == PlayModeStateChange.EnteredEditMode) {
					s_allowingPlay = false;
				}
				return;
			}
			if(s_allowingPlay) {
				// The compile finished and we are entering Play mode now.
				s_allowingPlay = false;
				return;
			}
			if(!SystemHotReloadWindow.CompileBeforePlay) {
				return;
			}
			if(SystemCompiler.state == ECSSystemCompileState.Compiling) {
				EditorApplication.isPlaying = false;
				Debug.LogWarning("ECS compile is running. Play mode entry is delayed until the compile finishes.");
				return;
			}
			if(!HasOutdatedEcsGraphs()) {
				return;
			}
			EditorApplication.isPlaying = false;
			s_allowingPlay = true;
			SystemCompiler.GenerateAndCompileGraphs(success => {
				if(success) {
					// Enter Play on the next editor update, after the cancelled Play transition has settled.
					EditorApplication.delayCall += () => {
						EditorApplication.isPlaying = true;
					};
				}
				else {
					s_allowingPlay = false;
					Debug.LogError("ECS compile failed before Play mode. Fix the errors, then press Play again.");
				}
			});
		}

		static bool HasOutdatedEcsGraphs() {
			var graphs = GraphEditorUtility.FindAllGraphAssets().Where(g => g is IDOTSGraph).ToArray();
			if(graphs.Length == 0) {
				return false;
			}
			if(SystemCompiler.AreGraphsUpToDate(graphs)) {
				return false;
			}
			if(!File.Exists(SystemCompiler.OutputDllPath)) {
				return true;
			}
			var dllTime = File.GetLastWriteTimeUtc(SystemCompiler.OutputDllPath);
			foreach(var graph in graphs) {
				var path = AssetDatabase.GetAssetPath(graph);
				if(string.IsNullOrEmpty(path)) {
					continue;
				}
				if(File.Exists(path) && File.GetLastWriteTimeUtc(path) > dllTime) {
					return true;
				}
			}
			return false;
		}
	}
}
