using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace HitScoreVisualizer.HarmonyPatches;

[HarmonyPatch(typeof(GameplayCoreInstaller), nameof(GameplayCoreInstaller.InstallBindings))]
internal class PersistentScoreEffectPatch
{
	private static readonly MethodInfo GetZenMode = AccessTools.PropertyGetter(typeof(GameplayModifiers), nameof(GameplayModifiers.zenMode));
	private static readonly MethodInfo GetNoTextsAndHuds = AccessTools.PropertyGetter(typeof(PlayerSpecificSettings), nameof(PlayerSpecificSettings.noTextsAndHuds));

	/*
	 * Changes:
	 *	- if (!playerSpecificSettings.noTextsAndHuds && !gameplayModifiers.zenMode)
	 *	+ if (!gameplayModifiers.zenMode && (!playerSpecificSettings.noTextsAndHuds || overrideNoTextsAndHuds))
	 *	  {
	 * 	  	  Container.Bind<NoteCutScoreSpawner>().FromComponentInNewPrefab(_noteCutScoreSpawnerPrefab).AsSingle().NonLazy();
	 *	  }
	 *
	 * Description: Binds the NoteCutScoreSpawner when "No Texts And Huds" is enabled, and the "Override No Texts And Huds"
	 * setting in HitScoreVisualizer is enabled
	 */

	public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		var matcher = new CodeMatcher(instructions)
			.MatchStartForward(
				new CodeMatch(i => i.IsLdloc()),
				new CodeMatch(OpCodes.Callvirt, GetNoTextsAndHuds),
				new CodeMatch(i => i.opcode == OpCodes.Brtrue || i.opcode == OpCodes.Brtrue_S),
				new CodeMatch(i => i.IsLdloc()),
				new CodeMatch(OpCodes.Callvirt, GetZenMode),
				new CodeMatch(i => i.opcode == OpCodes.Brtrue || i.opcode == OpCodes.Brtrue_S)
			)
			.ThrowIfInvalid("Couldn't find match for if (!playerSpecificSettings.noTextsAndHuds && !gameplayModifiers.zenMode)");

		// Reuse the game's own local loads so we don't depend on local variable indices
		var loadPlayerSpecificSettings = matcher.Instruction.Clone();
		var loadGameplayModifiers = matcher.InstructionAt(3).Clone();
		var labels = matcher.Instruction.ExtractLabels();

		return matcher
			// remove everything in the if statement but the last "Brtrue"; we will use that to check our delegate result and end the if statement
			.RemoveInstructions(5)
			.Insert(new List<CodeInstruction>
			{
				loadPlayerSpecificSettings.WithLabels(labels),
				loadGameplayModifiers,
				Transpilers.EmitDelegate<Func<PlayerSpecificSettings, GameplayModifiers, bool>>(
					((playerSpecificSettings, gameplayModifiers) =>
						!gameplayModifiers.zenMode && (!playerSpecificSettings.noTextsAndHuds || Plugin.Config.OverrideNoTextsAndHuds)))
			})
			.Advance(3)
			// replace the "Brtrue" with "Brfalse" because we're using a single bool check instead of &&
			.SetOpcodeAndAdvance(OpCodes.Brfalse)
			.InstructionEnumeration();
	}
}
