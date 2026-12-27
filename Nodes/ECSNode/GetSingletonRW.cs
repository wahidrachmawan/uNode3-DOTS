using UnityEngine;
using System;
using Unity.Entities;

namespace MaxyGames.UNode.Nodes {
	[NodeMenu("ECS/Data", "GetSingletonRW", scope = NodeScope.ECSGraph, outputs = new[] { typeof(RefRW<>) })]
	public class GetSingletonRW : ValueNode {
		[Filter(typeof(IComponentData), DisplayAbstractType = false)]
		public SerializedType type = SerializedType.None;

		protected override Type ReturnType() {
			if(type.isAssigned) {
				try {
					return ReflectionUtils.MakeGenericType(typeof(RefRW<>), type);
				}
				catch { }
			}
			return typeof(object);
		}

		public override string GetRichTitle() {
			return $"Get Singleton RW: {type.GetRichName()}";
		}

		public override void OnGeneratorInitialize() {
			base.OnGeneratorInitialize();
			if(type.type == null) return;
			string code = ECSGraphUtility.GetValueCode(
				this,
				"singletonRW_" + type.type.Name,
				type,
				mode => CG.Invoke(typeof(SystemAPI), nameof(SystemAPI.GetSingletonRW), new[] { type.type }),
				PortAccessibility.ReadWrite);
			CG.RegisterUserObject<Func<string>>(() => code, ("code", this));
		}

		protected override string GenerateValueCode() {
			var func = CG.GetUserObject<Func<string>>(("code", this));
			return func?.Invoke();
		}

		public override void CheckError(ErrorAnalyzer analyzer) {
			base.CheckError(analyzer);
			analyzer.CheckValue(type, nameof(type), this);
		}
	}
}
