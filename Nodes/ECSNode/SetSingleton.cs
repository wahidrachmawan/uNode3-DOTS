using UnityEngine;
using System;
using Unity.Entities;

namespace MaxyGames.UNode.Nodes {
	[NodeMenu("ECS/Flow", "SetSingleton", scope = NodeScope.ECSGraph, hasFlowInput = true, hasFlowOutput = true, inputs = new[] { typeof(IComponentData) })]
	public class SetSingleton : FlowNode {
		[Filter(typeof(IComponentData), DisplayAbstractType = false)]
		public SerializedType type = SerializedType.None;

		[NonSerialized]
		public ValueInput value;

		protected override void OnRegister() {
			base.OnRegister();
			value = ValueInput(nameof(value), () => type.type ?? typeof(IComponentData));
			value.SetTooltip("The singleton value to set.");
		}

		public override string GetRichTitle() {
			return $"Set Singleton: {type.GetRichName()}";
		}

		protected override string GenerateFlowCode() {
			if(type.type == null) {
				return CG.FlowFinish(enter, exit);
			}
			string code = CG.Invoke(typeof(SystemAPI), nameof(SystemAPI.SetSingleton), new[] { type.type }, value.CGValue()).AddSemicolon();
			return CG.Flow(code, CG.FlowFinish(enter, exit));
		}

		public override void CheckError(ErrorAnalyzer analyzer) {
			base.CheckError(analyzer);
			analyzer.CheckValue(type, nameof(type), this);
		}
	}
}
