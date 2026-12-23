#pragma warning disable 0618
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MaxyGames.CompilerBuilder;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Unity.CompilationPipeline.Common.ILPostProcessing;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
using UnityEngine;

namespace MaxyGames.UNode.Editors {
	public static class SystemCompiler {
		public static string OutputPath => "Library/uNode_ECS/" + OutputName;
		public static string OutputDirectory => "Library/uNode_ECS";
		public static string OutputName => "SystemAssembly";
		public static string OutputDllPath => OutputPath + ".dll";
		public static string OutputPdbPath => OutputPath + ".pdb";

		static string ScriptAssemlyPath => "Library/ScriptAssemblies";

		public static string OutputProjectDirectory => GenerationUtility.generatedPath + Path.DirectorySeparatorChar + "ECS_System";

		private static int m_fileIndex = 0;

		internal static bool useAssemblyBuilder = false;

		public static ECSSystemCompileState state { get; private set; } = ECSSystemCompileState.Idle;
		public static ECSCompileResult lastResult { get; private set; }
		public static event Action<ECSCompileResult> onCompileFinished;

		const double CompileTimeoutSeconds = 120;

		static int m_compileID;
		static int m_compileSystemCount;
		static System.Diagnostics.Stopwatch m_compileWatch;

		/// <summary>Returns false when a compile is already running.</summary>
		static bool BeginCompile(int systemCount) {
			if(state == ECSSystemCompileState.Compiling) {
				Debug.Log("ECS compile is already running.");
				return false;
			}
			state = ECSSystemCompileState.Compiling;
			m_compileID++;
			m_compileSystemCount = systemCount;
			m_compileWatch = System.Diagnostics.Stopwatch.StartNew();
			EditorApplication.update += CheckCompileTimeout;
			return true;
		}

		static void CheckCompileTimeout() {
			if(m_compileWatch.Elapsed.TotalSeconds > CompileTimeoutSeconds) {
				Debug.LogError("ECS compile timed out after " + CompileTimeoutSeconds + " seconds.");
				FinishCompile(m_compileID, false, null, "Compile timed out.", null);
			}
		}

		/// <summary>Must be called on the main thread. Ignores results from an older compile.</summary>
		static void FinishCompile(int compileID, bool success, List<ECSCompileMessage> messages, string failureReason, Action<bool> callback) {
			if(compileID != m_compileID) {
				return;
			}
			EditorApplication.update -= CheckCompileTimeout;
			var result = new ECSCompileResult() {
				success = success,
				title = failureReason,
				systemCount = m_compileSystemCount,
				durationSeconds = m_compileWatch.Elapsed.TotalSeconds,
				finishedAt = DateTime.Now,
				messages = messages != null ? messages.ToArray() : Array.Empty<ECSCompileMessage>(),
			};
			lastResult = result;
			state = success ? ECSSystemCompileState.Succeeded : ECSSystemCompileState.Failed;
			callback?.Invoke(success);
			onCompileFinished?.Invoke(result);
		}

		internal class BuildProcessor : UnityEditor.Build.IPreprocessBuildWithReport, UnityEditor.Build.IPostprocessBuildWithReport {
			public int callbackOrder => int.MinValue + 1000;

			public void OnPreprocessBuild(BuildReport report) {
				var graphs = GraphEditorUtility.FindAllGraphAssets().Where(obj => obj.GetType().FullName == "MaxyGames.UNode.ECSGraph").ToArray();
				var scripts = GenerationUtility.GenerateScriptForGraphs(graphs, "Build_ECS_System");
				var dir = OutputProjectDirectory;
				foreach(var script in scripts) {
					string path;
					if(string.IsNullOrWhiteSpace(script.Namespace) == false) {
						Directory.CreateDirectory(dir + Path.DirectorySeparatorChar + script.Namespace);
						path = Path.GetFullPath(dir) + Path.DirectorySeparatorChar + script.Namespace + Path.DirectorySeparatorChar + script.fileName + ".cs";
					}
					else {
						path = Path.GetFullPath(dir) + Path.DirectorySeparatorChar + script.fileName + ".cs";
					}
					if(File.Exists(path)) {
						List<ScriptInformation> informations;
						var generatedScript = script.ToScript(out informations, true);
						using(StreamWriter sw = new StreamWriter(path)) {
							if(informations != null) {
								uNodeEditor.SavedData.RegisterGraphInfos(informations, script.graphOwner, path);
							}
							sw.Write(GenerationUtility.ConvertLineEnding(generatedScript, Application.platform != RuntimePlatform.WindowsEditor));
							sw.Close();
						}
					}
				}
			}

			public void OnPostprocessBuild(BuildReport report) {
				if(Directory.Exists(OutputProjectDirectory)) {
					// Clean up generated scripts after build
					var buildScripts = Directory.GetFiles(OutputProjectDirectory, "*.cs", SearchOption.AllDirectories);
					foreach(var script in buildScripts) {
						try {
							File.Delete(script);
						}
						catch(Exception ex) {
							Debug.LogError($"Failed to delete build script {script}: {ex.Message}");
						}
					}
				}
			}
		}

		public static void GenerateAndCompileGraphs() {
			var graphs = GraphEditorUtility.FindAllGraphAssets().Where(obj => {
				return obj is IDOTSGraph;
			}).ToArray();
			GenerateAndCompile(graphs);
		}

		/// <summary>Generate and compile only the given DOTS graph.</summary>
		public static void GenerateAndCompileGraph(UnityEngine.Object graph) {
			if(graph == null || !(graph is IDOTSGraph)) {
				Debug.LogError("Only DOTS graphs can be compiled with the ECS compiler.");
				return;
			}
			if(!IsGeneratedBySystemCompiler(graph)) {
				Debug.LogWarning($"Skip compile for '{AssetDatabase.GetAssetPath(graph)}': the graph has a manual .cs script.");
				return;
			}
			GenerateAndCompile(new[] { graph });
		}

		static void GenerateAndCompile(UnityEngine.Object[] graphs) {
			if(state == ECSSystemCompileState.Compiling) {
				Debug.Log("ECS compile is already running.");
				return;
			}
			if(graphs == null || graphs.Length == 0) {
				Debug.LogWarning("No ECS graphs to compile.");
				return;
			}
			var scripts = GenerationUtility.GenerateScriptForGraphs(graphs, "ECS_System");
			var generated = scripts
				.Where(s => s != null && s.graphOwner != null && IsGeneratedBySystemCompiler(s.graphOwner))
				.ToArray();
			var map = BuildScriptGraphMap(generated);
			var paths = generated
				.Select(s => GenerationUtility.GetGraphData(s.graphOwner).path)
				.Where(p => !string.IsNullOrEmpty(p) && File.Exists(p))
				.Distinct()
				.ToArray();
			if(paths.Length == 0) {
				Debug.LogWarning("The ECS compiler generated no script to compile.");
				return;
			}
			CompileScripts(paths, graphs.Length, map, null);
		}

		/// <summary>Same check as GenerationUtility.GenerateScriptForGraphs: a sibling .cs means the graph is compiled manually.</summary>
		static bool IsGeneratedBySystemCompiler(UnityEngine.Object graph) {
			var assetPath = AssetDatabase.GetAssetPath(graph);
			if(string.IsNullOrEmpty(assetPath)) {
				return true;
			}
			return File.Exists(assetPath.RemoveLast(6).Add("cs")) == false;
		}

		static Dictionary<string, string> BuildScriptGraphMap(CG.GeneratedData[] scripts) {
			var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach(var script in scripts) {
				var graphPath = AssetDatabase.GetAssetPath(script.graphOwner);
				if(string.IsNullOrEmpty(graphPath)) {
					continue;
				}
				map[NormalizePath(GetTempScriptPath(script))] = graphPath;
			}
			return map;
		}

		// Must match the folder and file naming in GenerationUtility.GenerateScriptForGraphs.
		static string GetTempScriptPath(CG.GeneratedData script) {
			var dir = "TempScript" + Path.DirectorySeparatorChar + "ECS_System";
			if(string.IsNullOrWhiteSpace(script.Namespace) == false) {
				return Path.GetFullPath(dir + Path.DirectorySeparatorChar + script.Namespace + Path.DirectorySeparatorChar + script.fileName + ".cs");
			}
			return Path.GetFullPath(dir + Path.DirectorySeparatorChar + script.fileName + ".cs");
		}

		static string NormalizePath(string path) {
			try {
				return Path.GetFullPath(path).Replace('\\', '/');
			}
			catch {
				return path.Replace('\\', '/');
			}
		}

		static ECSCompileMessage CreateMessage(Dictionary<string, string> scriptGraphMap, string file, int line, int column, bool isWarning, string code, string text) {
			string fullPath = string.IsNullOrEmpty(file) ? string.Empty : NormalizePath(file);
			string graphAssetPath = string.Empty;
			if(scriptGraphMap != null && !string.IsNullOrEmpty(fullPath)) {
				scriptGraphMap.TryGetValue(fullPath, out graphAssetPath);
			}
			return new ECSCompileMessage() {
				scriptPath = fullPath,
				graphAssetPath = graphAssetPath ?? string.Empty,
				line = line,
				column = column,
				isWarning = isWarning,
				code = code ?? string.Empty,
				text = CleanErrorText(text),
			};
		}

		// CodeCompiler appends " | source script: ..." to each message. Keep the message only.
		static string CleanErrorText(string text) {
			if(string.IsNullOrEmpty(text)) {
				return string.Empty;
			}
			int index = text.IndexOf(" | source script: ", StringComparison.Ordinal);
			if(index >= 0) {
				text = text.Substring(0, index);
			}
			return text.Trim();
		}

		static void LogCompileResult(bool success, string failureReason, List<ECSCompileMessage> messages) {
			int errorCount = 0;
			int warningCount = 0;
			if(messages != null) {
				foreach(var m in messages) {
					if(m == null) continue;
					if(m.isWarning) {
						warningCount++;
						Debug.LogWarning(m.ToDisplayString());
					}
					else {
						errorCount++;
						Debug.LogError(m.ToDisplayString());
					}
				}
			}
			if(success) {
				Debug.Log($"ECS compile: {m_compileSystemCount} system(s) in {m_compileWatch.ElapsedMilliseconds} ms. Warnings: {warningCount}. Compiled to: {OutputPath}");
			}
			else {
				Debug.LogError($"ECS compile failed ({errorCount} error(s), {warningCount} warning(s)): {failureReason}");
			}
		}

		/// <summary>
		/// Open the graph node that produced a compile message. Falls back to the graph asset,
		/// then to the generated .cs at the reported line.
		/// </summary>
		public static bool OpenMessage(ECSCompileMessage message) {
			if(message == null) {
				return false;
			}
			if(!string.IsNullOrEmpty(message.scriptPath)) {
				var normalized = NormalizePath(message.scriptPath);
				foreach(var info in uNodeEditor.SavedData.scriptInformations) {
					if(info == null || string.IsNullOrEmpty(info.path)) {
						continue;
					}
					if(string.Equals(NormalizePath(info.path), normalized, StringComparison.OrdinalIgnoreCase) == false) {
						continue;
					}
					if(message.line > 0) {
						int line = message.line - 1;
						int column = message.column > 0 ? message.column - 1 : -1;
						var element = uNodeEditor.GetElementFromScript(info, line, column);
						if(element != null) {
							uNodeEditor.Highlight(element);
							uNodeEditor.window?.ChangeEditorSelection(element);
							return true;
						}
					}
				}
			}
			if(!string.IsNullOrEmpty(message.graphAssetPath)) {
				var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(message.graphAssetPath);
				if(asset is IGraph graph) {
					uNodeEditor.Open(graph);
					return true;
				}
			}
			if(!string.IsNullOrEmpty(message.scriptPath) && File.Exists(message.scriptPath)) {
				UnityEditorInternal.InternalEditorUtility.OpenFileAtLineExternal(message.scriptPath, Math.Max(1, message.line));
				return true;
			}
			return false;
		}

		public static void CompileScripts(string[] scriptPaths, Action<bool> callback = null) {
			CompileScripts(scriptPaths, scriptPaths != null ? scriptPaths.Length : 0, null, callback);
		}

		static void CompileScripts(string[] scriptPaths, int systemCount, Dictionary<string, string> scriptGraphMap, Action<bool> callback) {
			if(scriptPaths == null || scriptPaths.Length == 0) {
				Debug.LogWarning("No ECS scripts to compile.");
				return;
			}
			if(!BeginCompile(systemCount)) {
				return;
			}
			int compileID = m_compileID;
			if(useAssemblyBuilder) {
				if(File.Exists(OutputPath + m_fileIndex + ".dll")) {
					try {
						File.Delete(OutputPath + m_fileIndex + ".dll");
						File.Delete(OutputPath + m_fileIndex + ".pdb");
					}
					catch { }
				}

				var path = OutputPath + ++m_fileIndex;
				Directory.CreateDirectory(OutputDirectory);
				// Use AssemblyBuilder
				var builder = new AssemblyBuilder(path, scriptPaths);

				builder.flags = AssemblyBuilderFlags.EditorAssembly;
				builder.referencesOptions = ReferencesOptions.UseEngineModules;

				if(RoslynUtility.AssemblyCSharp != null) {
					builder.additionalDefines = RoslynUtility.AssemblyCSharp.defines;
					builder.additionalReferences = RoslynUtility.AssemblyCSharp.allReferences.Append(RoslynUtility.AssemblyCSharp.outputPath).ToArray();
				}

				builder.buildFinished += (builtPath, result) => {
					var messages = new List<ECSCompileMessage>();
					bool valid = true;
					foreach(var msg in result) {
						bool isWarning = msg.type == CompilerMessageType.Warning;
						if(msg.type == CompilerMessageType.Error) {
							valid = false;
						}
						// Leave the code empty here. Roslyn reports the code (errorNumber); AssemblyBuilder messages do not need it.
						messages.Add(CreateMessage(scriptGraphMap, msg.file, msg.line, msg.column, isWarning, null, msg.message));
					}
					if(valid == false) {
						LogCompileResult(false, "Compile failed.", messages);
						FinishCompile(compileID, false, messages, "Compile failed.", callback);
						return;
					}
					RunILPP(builtPath, out var rawAssembly, out var rawPdb);
					File.WriteAllBytes(OutputDllPath, rawAssembly);
					File.WriteAllBytes(OutputPdbPath, rawPdb);
					LogCompileResult(true, null, messages);
					HotReloadSystemManager.LoadCompiledAssembly();
					FinishCompile(compileID, true, messages, null, callback);
					if(Application.isPlaying) {
						HotReloadSystemManager.UninjectSystems(false);
						HotReloadSystemManager.InjectSystems(false);
					}
				};

				builder.buildStarted += path => Debug.Log($"Starting compile {scriptPaths.Length} scripts.\n" + string.Join('\n', scriptPaths.Select(p => "Path => " + p)));

				if(!builder.Build()) {
					LogCompileResult(false, "Compile failed to start.", null);
					FinishCompile(compileID, false, new List<ECSCompileMessage>(), "Compile failed to start.", callback);
				}
			}
			else {
				var filename = "SystemTemp" + ++m_fileIndex;
				Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));

				if(RoslynUtility.AssemblyCSharp != null) {
					var option = RoslynCodeCompiler.CreateCompilerOption(RoslynUtility.AssemblyCSharp, filename);
					option.References = option.References.Append(Path.GetFullPath(RoslynUtility.AssemblyCSharp.outputPath)).ToArray();
					option.SourceFiles = scriptPaths;

					int progressID = -1;
					float time = uNodeThreadUtility.time;
					float total = 3;
					bool progresFinish = false;
					const float progressTimeout = 10;

					uNodeThreadUtility.ExecuteWhile(() => {
						var current = uNodeThreadUtility.time - time;
						if(progresFinish || current >= progressTimeout) {
							// We've finished - remove progress bar.
							if(Progress.Exists(progressID)) {
								Progress.Remove(progressID);
								progressID = -1;
							}
							return false;
						}
						float curr = current;
						if(curr >= total) {
							curr = total;
						}
						// Do we need to create the progress bar?
						if(!Progress.Exists(progressID)) {
							progressID = Progress.Start(
								"uNode - Compiling ECS Graphs",
								"Compiling ECS System...",
								Progress.Options.Managed);
						}

						Progress.Report(
							progressID,
							curr / total + 0.1f,
							$"Compiling ECS System....");
						return true;
					}, static () => { });

					Debug.Log("Starting compiling graphs...");

					var stopwatch = new System.Diagnostics.Stopwatch();
					stopwatch.Start();

					RoslynCodeCompiler.Run(option, result => {
						// This callback runs on a background thread. Only prepare plain data here.
						progresFinish = true;
						bool compilerSucceeded = result != null && result.Success;
						bool success = compilerSucceeded;
						string failureReason = success ? null : "Compile failed.";
						var messages = new List<ECSCompileMessage>();
						try {
							if(result != null && result.Errors != null) {
								foreach(var e in result.Errors) {
									// result.Errors also lists hidden diagnostics such as CS8019 Unnecessary using directive
									// with isWarning = false. Keep them only when the compile failed.
									if(!e.isWarning && (compilerSucceeded || e.errorNumber == "CS8019")) {
										continue;
									}
									messages.Add(CreateMessage(scriptGraphMap, e.fileName, e.errorLine, e.errorColumn, e.isWarning, e.errorNumber, e.errorText));
								}
							}
							if(success) {
								var dllPath = result.OutputPath;
								var pdbPath = Path.ChangeExtension(dllPath, ".pdb");
								if(File.Exists(dllPath) && File.Exists(pdbPath)) {
									File.Copy(dllPath, OutputDllPath, true);
									File.Copy(pdbPath, OutputPdbPath, true);
								}
								else {
									success = false;
									failureReason = "Compiler output was not found.";
								}
							}
						}
						catch(Exception ex) {
							success = false;
							failureReason = ex.Message;
						}
						stopwatch.Stop();
						uNodeThreadUtility.Queue(() => {
							if(compileID != m_compileID) {
								// The watchdog already failed this run.
								return;
							}
							LogCompileResult(success, failureReason, messages);
							if(success) {
								HotReloadSystemManager.LoadCompiledAssembly();
							}
							FinishCompile(compileID, success, messages, failureReason, callback);
							if(success && Application.isPlaying) {
								HotReloadSystemManager.UninjectSystems(false);
								HotReloadSystemManager.InjectSystems(false);
							}
						});
					});
				}
				else {
					var message = "No Assembly-CSharp in project, compilation will be terminated.";
					LogCompileResult(false, message, null);
					FinishCompile(compileID, false, new List<ECSCompileMessage>(), message, callback);
				}
			}
		}

		static Type loaderType => "Unity.Burst.Editor.BurstLoader".ToType(false);
		static Type burstCompilerType => "Unity.Burst.BurstCompiler".ToType(false);

		static DateTime m_LastCompiledTime;
		//static int m_BurstCompileIndex;
		static List<string> m_AllSystemAssemblies = new();

		internal static void NotifyBurst(string dllPath) {
			if(loaderType == null || burstCompilerType == null) return;
			var pdbPath = Path.ChangeExtension(dllPath, ".pdb");
			if(RoslynUtility.AssemblyCSharp != null && File.Exists(dllPath) && File.Exists(pdbPath)) {
				var destDllPath = Path.Combine(ScriptAssemlyPath, OutputName + /*(m_BurstCompileIndex) +*/ ".dll");
				var destPdbPath = Path.ChangeExtension(destDllPath, ".pdb");

				var lastWriteTime = File.GetLastWriteTime(dllPath);
				//Notify only when the system compiler is changed.
				if(lastWriteTime != m_LastCompiledTime || File.Exists(destDllPath) == false) {
					m_LastCompiledTime = lastWriteTime;

#if UNODE_DEV
					Debug.Log("Notified Burst Compiler");
#endif

					File.Copy(dllPath, destDllPath, true);
					File.Copy(pdbPath, destPdbPath, true);

					NotifyCompilationStarted();
					foreach(var p in m_AllSystemAssemblies) {
						var path = Path.GetFullPath(p);
						//Debug.Log("Skipping system assembly for burst: " + path);
						NotifyAssemblyCompilationNotRequired(path);
					}

					var finishedPath = Path.GetFullPath(destDllPath);
					foreach(var path in Directory.GetFiles(ScriptAssemlyPath, "*.dll")) {
						var p = Path.GetFullPath(path);
						if(finishedPath == p) {
							continue;
						}
						NotifyAssemblyCompilationNotRequired(p);
					}
					NotifyAssemblyCompilationFinished(finishedPath, RoslynUtility.AssemblyCSharp.defines);
					NotifyCompilationFinished();

					//try {
					//	if(File.Exists(oldDllPath)) {
					//		File.Delete(oldDllPath);
					//		var oldPdbPath = Path.ChangeExtension(oldDllPath, ".pdb");
					//		if(File.Exists(oldPdbPath)) {
					//			File.Delete(oldPdbPath);
					//		}
					//	}
					//	else {
					//		oldDllPath = null;
					//	}
					//}
					//catch { }

					m_AllSystemAssemblies.Add(destDllPath);
				}
			}

			static void NotifyCompilationStarted() {
				var notifyCompilationStarted = burstCompilerType.GetMemberCached("NotifyCompilationStarted") as MethodInfo;
				var getAssemblyFolders = loaderType.GetMemberCached("GetAssemblyFolders") as MethodInfo;
				notifyCompilationStarted.InvokeOptimized(null, getAssemblyFolders.InvokeOptimized(null), new string[0]);
			}

			static void NotifyAssemblyCompilationFinished(string path, string[] defines) {
				burstCompilerType.GetMemberCached("NotifyAssemblyCompilationFinished").ConvertTo<MethodInfo>().InvokeOptimized(null, Path.GetFileNameWithoutExtension(path), defines);
			}

			static void NotifyAssemblyCompilationNotRequired(string path) {
				burstCompilerType.GetMemberCached("NotifyAssemblyCompilationNotRequired").ConvertTo<MethodInfo>().InvokeOptimized(null, Path.GetFileNameWithoutExtension(path));
			}

			static void NotifyCompilationFinished() {
				burstCompilerType.GetMemberCached("NotifyCompilationFinished").ConvertTo<MethodInfo>().InvokeOptimized(null);
			}
		}

		//public static void CompileAllCSX() {
		//	string fullPath = Path.Combine(Directory.GetCurrentDirectory(), CSXPath);
		//	string[] csxFiles = Directory.GetFiles(fullPath, "*.csx", SearchOption.AllDirectories);

		//	if(csxFiles.Length == 0) {
		//		Debug.LogWarning("No .csx files found.");
		//		return;
		//	}
		//	CompileScripts(csxFiles, success => {
		//		if(success) {
		//			Debug.Log("All .csx files compiled successfully.");
		//		}
		//		else {
		//			Debug.LogError("Failed to compile .csx files.");
		//		}
		//	});
		//}

		static void RunILPP(string path, out byte[] rawAssembly, out byte[] rawPdb) {
			rawAssembly = null;
			rawPdb = null;
			var ilpp = new List<ILPostProcessor>();
			var references = new List<string>();
			foreach(var assembly in EditorReflectionUtility.GetAssemblies()) {
				var name = assembly.GetName().Name;
				if(name.StartsWith("Unity.") && name.EndsWith("CodeGen")) {
					//Debug.Log("Gen: " + name);
					foreach(var type in assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract && (typeof(ILPostProcessor).IsAssignableFrom(t)))) {
						ilpp.Add((ILPostProcessor)Activator.CreateInstance(type));
					}
				}
				//Skip AssetStoreTools assembly
				if(assembly.GetName().Name.StartsWith("AssetStoreTools", StringComparison.Ordinal))
					continue;
				var loc = assembly.Location;
				if(!string.IsNullOrEmpty(loc)) {
					references.Add(assembly.Location);
				}
			}
			var rawAssembly1 = File.ReadAllBytes(path + ".dll");
			var rawPdb1 = File.ReadAllBytes(path + ".pdb");
			var compiledAssembly = new uNodeECSCompiledAssembly(rawAssembly1, rawPdb1, path, references.ToArray(), new string[0]);
			foreach(var v in ilpp) {
				if(v.GetType().Name == "BurstILPostProcessor") continue;
				if(v.WillProcess(compiledAssembly)) {
					var iLPostProcessResult = v.Process(compiledAssembly);
					//Debug.Log(v.GetType() + ": " + iLPostProcessResult);
					if(iLPostProcessResult == null) {
						continue;
					}
					//if(iLPostProcessResult.Diagnostics != null) {
					//	Debug.Log(string.Join('\n', iLPostProcessResult.Diagnostics.Select(v => v.MessageData)));
					//}
					if(iLPostProcessResult.InMemoryAssembly != null) {
						if(iLPostProcessResult.InMemoryAssembly.PeData == null) {
							Debug.Log("ILPostProcessor produced an assembly without PE data");
						}
						compiledAssembly.InMemoryAssembly = iLPostProcessResult.InMemoryAssembly;
					}
				}
			}
			rawAssembly = compiledAssembly.InMemoryAssembly.PeData;
			rawPdb = compiledAssembly.InMemoryAssembly.PdbData;
		}
	}
}
