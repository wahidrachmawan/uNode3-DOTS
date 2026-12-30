using UnityEditor;

using UnityEditor.ShortcutManagement;

using UnityEngine;

using UnityEngine.UIElements;

using UnityEditor.UIElements;

using System.Collections.Generic;

using System;

using System.Linq;



namespace MaxyGames.UNode.Editors {

	public class SystemHotReloadWindow : EditorWindow {

		[MenuItem("Tools/uNode ECS/System Hot Reload", false, 1000)]

		public static void Open() => GetWindow<SystemHotReloadWindow>("System Hot Reload");



		[MenuItem("Tools/uNode ECS/Compile ECS Graphs", false, 0)]

		public static void CompileAllGraphs() {

			SystemCompiler.GenerateAndCompileGraphs();

		}



		// No default key. Assign a key in Edit > Shortcuts > "uNode ECS/Compile ECS Graphs" if wanted.

		[Shortcut("uNode ECS/Compile ECS Graphs")]

		static void Shortcut_CompileAllGraphs(ShortcutArguments args) {

			CompileAllGraphs();

		}



		[MenuItem("Tools/uNode ECS/Compile ECS Graphs Before Play", false, 20)]

		static void ToggleCompileBeforePlay() {

			CompileBeforePlay = !CompileBeforePlay;

			Debug.Log("Compile ECS graphs before Play: " + (CompileBeforePlay ? "On" : "Off"));

		}



		[MenuItem("Tools/uNode ECS/Compile ECS Graphs Before Play", true)]

		static bool ValidateToggleCompileBeforePlay() {

			Menu.SetChecked("Tools/uNode ECS/Compile ECS Graphs Before Play", CompileBeforePlay);

			return true;

		}



		[MenuItem("Tools/uNode ECS/Incremental Compile", false, 21)]

		static void ToggleIncrementalCompile() {

			IncrementalCompile = !IncrementalCompile;

			Debug.Log("Incremental ECS compile: " + (IncrementalCompile ? "On" : "Off"));

		}



		[MenuItem("Tools/uNode ECS/Incremental Compile", true)]

		static bool ValidateToggleIncrementalCompile() {

			Menu.SetChecked("Tools/uNode ECS/Incremental Compile", IncrementalCompile);

			return true;

		}



#if UNODE_DEV
		[MenuItem("Tools/uNode ECS/Run Self-Test", false, 30)]

		static void RunSelfTest() {

			ECSGraphSelfTest.Run();

		}
#endif



		public static bool AutoInject {

			get => EditorPrefs.GetBool("UNODE_DOTS_AUTO_INJECT", true);

			set {

				EditorPrefs.SetBool("UNODE_DOTS_AUTO_INJECT", value);

			}

		}



		public static bool CompileBeforePlay {

			get => EditorPrefs.GetBool("UNODE_DOTS_COMPILE_BEFORE_PLAY", true);

			set => EditorPrefs.SetBool("UNODE_DOTS_COMPILE_BEFORE_PLAY", value);

		}



		public static bool IncrementalCompile {

			get => EditorPrefs.GetBool("UNODE_DOTS_INCREMENTAL_COMPILE", true);

			set => EditorPrefs.SetBool("UNODE_DOTS_INCREMENTAL_COMPILE", value);

		}



		private ListView systemListView;

		private ListView messageListView;

		private Label statusLabel;

		private Button compileButton;

		private readonly List<ECSCompileMessage> displayedMessages = new();



		void OnEnable() {

			var root = rootVisualElement;



			compileButton = new Button(() => {

				SystemCompiler.GenerateAndCompileGraphs();

			}) { text = "Compile + Reload" };

			root.Add(compileButton);



			root.Add(new Button(() => {

				HotReloadSystemManager.EnsureLoadCompiledAssembly();

				HotReloadSystemManager.InjectSystems();

				Refresh();

			}) { text = "Inject Systems (Manual)" });



			root.Add(new Button(() => {

				HotReloadSystemManager.UninjectSystems();

				Refresh();

			}) { text = "UnInject Systems (Manual)" });



			var toggle = new Toggle("Enable Auto Inject");

			toggle.SetValueWithoutNotify(AutoInject);

			toggle.RegisterValueChangedCallback(evt => {

				AutoInject = evt.newValue;

			});

			root.Add(toggle);



			var compileBeforePlayToggle = new Toggle("Compile ECS Graphs Before Play");

			compileBeforePlayToggle.SetValueWithoutNotify(CompileBeforePlay);

			compileBeforePlayToggle.RegisterValueChangedCallback(evt => {

				CompileBeforePlay = evt.newValue;

			});

			root.Add(compileBeforePlayToggle);



			var incrementalToggle = new Toggle("Incremental Compile (skip unchanged graphs)");

			incrementalToggle.SetValueWithoutNotify(IncrementalCompile);

			incrementalToggle.RegisterValueChangedCallback(evt => {

				IncrementalCompile = evt.newValue;

			});

			root.Add(incrementalToggle);



			statusLabel = new Label();

			statusLabel.style.marginTop = 4;

			statusLabel.style.marginBottom = 4;

			statusLabel.style.whiteSpace = WhiteSpace.Normal;

			root.Add(statusLabel);



			messageListView = new ListView {

				makeItem = () => new Label(),

				bindItem = (el, i) => {

					var m = displayedMessages[i];

					((Label)el).text = m.ToDisplayString();

				},

				fixedItemHeight = 18,

				selectionType = SelectionType.Single,

				horizontalScrollingEnabled = true,

			};

			// A single click selects the row; open the node right away.

			messageListView.selectionChanged += OnMessageChosen;

			messageListView.itemsSource = displayedMessages;

			messageListView.style.maxHeight = 160;

			root.Add(messageListView);



			systemListView = new ListView {

				makeItem = () => new Label(),

				bindItem = (el, i) => ((Label)el).text = HotReloadSystemManager.ActiveSystemNames[i],

				fixedItemHeight = 18,

				selectionType = SelectionType.Single,

			};

			systemListView.itemsSource = HotReloadSystemManager.ActiveSystemNames;

			systemListView.itemsChosen += OnSystemChosen;



			root.Add(new Label("Active Systems:"));

			root.Add(systemListView);



			var spacer = new VisualElement();

			spacer.style.flexGrow = 1;

			root.Add(spacer);



			root.Add(new Button(() => {

				Refresh();

			}) { text = "Refresh" });



			SystemCompiler.onCompileFinished += OnCompileFinished;

			EditorApplication.playModeStateChanged += OnPlayModeChanged;

			Refresh();

		}



		private void OnDisable() {

			SystemCompiler.onCompileFinished -= OnCompileFinished;

			EditorApplication.playModeStateChanged -= OnPlayModeChanged;

		}



		private void OnCompileFinished(ECSCompileResult result) => Refresh();



		private void OnPlayModeChanged(PlayModeStateChange change) {

			if(change == PlayModeStateChange.EnteredPlayMode || change == PlayModeStateChange.ExitingPlayMode) {

				Refresh();

			}

		}



		private void OnMessageChosen(IEnumerable<object> chosen) {

			var first = chosen.FirstOrDefault() as ECSCompileMessage;

			if(first != null && !SystemCompiler.OpenMessage(first)) {

				Debug.LogWarning("Could not find the graph element for: " + first.ToDisplayString());

			}

		}



		private void OnSystemChosen(IEnumerable<object> chosen) {

			var first = chosen.FirstOrDefault() as string;

			if(first == null) {

				return;

			}

			int index = HotReloadSystemManager.ActiveSystemNames.IndexOf(first);

			if(index < 0 || index >= HotReloadSystemManager.ActiveSystemTypes.Count) {

				return;

			}

			OpenSystemGraph(HotReloadSystemManager.ActiveSystemTypes[index]);

		}



		private static void OpenSystemGraph(Type systemType) {

			if(systemType == null) {

				return;

			}

			foreach(var obj in GraphEditorUtility.FindAllGraphAssets()) {

				if(obj is IGraph graph && uNodeEditorUtility.GetFullScriptName(graph) == systemType.FullName) {

					uNodeEditor.Open(graph);

					return;

				}

			}

			Debug.LogWarning("No graph asset found for system: " + systemType.FullName);

		}



		private static string GetStatusText(ECSSystemCompileState state, ECSCompileResult result) {

			switch(state) {

				case ECSSystemCompileState.Idle:

					return "Idle. No compile in this editor session.";

				case ECSSystemCompileState.Compiling:

					return "Compiling...";

			}

			if(state == ECSSystemCompileState.UpToDate) {

				if(result == null) {

					return "Up to date. No ECS graph changed.";

				}

				return $"Up to date: {result.systemCount} graph(s), no ECS graph changed. Checked at {result.finishedAt:HH:mm:ss}.";

			}

			if(state == ECSSystemCompileState.Succeeded) {

				return $"Compiled {result.systemCount} system(s) in {result.durationSeconds:0.00} s. Finished at {result.finishedAt:HH:mm:ss}. Warnings: {result.warningCount}.";

			}

			string reason = string.IsNullOrEmpty(result.title) ? "" : " " + result.title;

			return $"Compile failed: {result.errorCount} error(s), {result.warningCount} warning(s).{reason}";

		}



		void Refresh() {

			if(statusLabel == null) {

				return;

			}

			var state = SystemCompiler.state;

			var result = SystemCompiler.lastResult;

			statusLabel.text = GetStatusText(state, result);

			displayedMessages.Clear();

			if(result != null && result.messages != null) {

				displayedMessages.AddRange(result.messages);

			}

			messageListView.RefreshItems();

			messageListView.style.display = displayedMessages.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;

			systemListView.RefreshItems();

			compileButton.SetEnabled(state != ECSSystemCompileState.Compiling);

		}

	}

}

