using System;
using System.IO;

namespace MaxyGames.UNode.Editors {
	public enum ECSSystemCompileState {
		Idle,
		Compiling,
		Succeeded,
		Failed,
		/// <summary>No graph changed since the last successful full compile. No compiler work ran.</summary>
		UpToDate,
	}

	public class ECSCompileMessage {
		/// <summary>Normalized full path of the generated script. Empty when unknown.</summary>
		public string scriptPath = string.Empty;
		/// <summary>Project path (Assets/...) of the graph asset. Empty when unknown.</summary>
		public string graphAssetPath = string.Empty;
		/// <summary>1-based line. 0 when unknown.</summary>
		public int line;
		/// <summary>1-based column. 0 when unknown.</summary>
		public int column;
		public bool isWarning;
		/// <summary>Compiler error id such as CS0001. Empty for AssemblyBuilder messages.</summary>
		public string code = string.Empty;
		public string text = string.Empty;

		static readonly string s_currentDirectory = Directory.GetCurrentDirectory().Replace('\\', '/');

		public string displayPath {
			get {
				if(scriptPath.StartsWith(s_currentDirectory, StringComparison.OrdinalIgnoreCase)) {
					return scriptPath.Substring(s_currentDirectory.Length).TrimStart('/');
				}
				return scriptPath;
			}
		}

		public string ToDisplayString() {
			string kind = isWarning ? "Warning" : "Error";
			string location = displayPath;
			if(!string.IsNullOrEmpty(location) && line > 0) {
				location += ":" + line;
			}
			string head = string.IsNullOrEmpty(location) ? $"({kind}): " : $"{location}: {kind}: ";
			return (head + $"{code} {text}").Trim();
		}
	}

	public class ECSCompileResult {
		public bool success;
		/// <summary>True when the compile was skipped because all graphs match the last full compile.</summary>
		public bool skipped;
		/// <summary>Short reason when the compile failed before the compiler reported errors, or null.</summary>
		public string title;
		public int systemCount;
		public double durationSeconds;
		public DateTime finishedAt;
		public ECSCompileMessage[] messages = Array.Empty<ECSCompileMessage>();

		public int errorCount => CountMessages(false);
		public int warningCount => CountMessages(true);

		int CountMessages(bool warnings) {
			int count = 0;
			foreach(var m in messages) {
				if(m != null && m.isWarning == warnings) {
					count++;
				}
			}
			return count;
		}
	}
}
