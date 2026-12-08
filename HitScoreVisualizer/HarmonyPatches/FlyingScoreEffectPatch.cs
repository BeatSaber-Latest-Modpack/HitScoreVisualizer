using HitScoreVisualizer.Models;
using HitScoreVisualizer.Utilities.Extensions;
using SiraUtil.Affinity;
using UnityEngine;

namespace HitScoreVisualizer.HarmonyPatches;

internal class FlyingScoreEffectPatch : IAffinity
{
	private readonly HsvConfigModel config;

	private FlyingScoreEffectPatch(HsvConfigModel config)
	{
		this.config = config;
	}

	// When the flying score effect spawns, InitAndPresent is called
	// When the post swing score changes - as the saber moves - HandleCutScoreBufferDidChange is called
	// When the post swing score stops changing - HandleCutScoreBufferDidFinish is called

	[AffinityPrefix]
	[AffinityPriority(1000)]
	[AffinityPatch(typeof(FlyingScoreEffect), nameof(FlyingScoreEffect.InitAndPresent))]
	internal bool InitAndPresent(ref FlyingScoreEffect __instance, IReadonlyCutScoreBuffer cutScoreBuffer, float duration, Vector3 targetPos)
	{
		var judgmentDetails = new JudgmentDetails(cutScoreBuffer)
		{
			AfterCutScore = config.AssumeMaxPostSwing ? cutScoreBuffer.noteScoreDefinition.maxAfterCutScore : cutScoreBuffer.afterCutScore,
		};

		var (text, color) = config.Judge(in judgmentDetails);
		// Since 1.46 the game renders cached number meshes with the TMP component disabled,
		// and tints them through a _FaceColor property block. HSV renders real TMP text instead,
		// so make sure the text component is on and no stale property block overrides our tint.
		__instance._text.enabled = true;
		__instance._text.renderer.SetPropertyBlock(EmptyPropertyBlock);
		__instance._text.text = text;
		__instance._color = color;
		__instance._cutScoreBuffer = cutScoreBuffer;
		__instance._maxCutDistanceScoreIndicator.enabled = false;
		__instance._colorAMultiplier = 1f;

		if (!cutScoreBuffer.isFinished)
		{
			cutScoreBuffer.RegisterDidChangeReceiver(__instance);
			cutScoreBuffer.RegisterDidFinishReceiver(__instance);
			__instance._registeredToCallbacks = true;
		}

		if (config.FixedPosition != null)
		{
			// Set current and target position to the desired fixed position
			targetPos = config.FixedPosition.Value;
			__instance.transform.position = targetPos;
		}
		else if (config.TargetPositionOffset != null)
		{
			targetPos += config.TargetPositionOffset.Value;
		}

		__instance.InitAndPresent(duration, targetPos, cutScoreBuffer.noteCutInfo.worldRotation, false);

		return false;
	}

	// 1.46 changed ManualUpdate to tint via a MaterialPropertyBlock (_FaceColor) and leave the vertex
	// color white. HSV's font material doesn't take that tint, so judgments showed up white.
	// Restore the pre-1.46 behaviour: tint through the TMP vertex color.
	[AffinityPrefix]
	[AffinityPatch(typeof(FlyingScoreEffect), nameof(FlyingScoreEffect.ManualUpdate))]
	internal bool ManualUpdate(FlyingScoreEffect __instance, float t)
	{
		var color = __instance._color with { a = __instance._color.a * __instance._fadeAnimationCurve.Evaluate(t) * __instance._colorAMultiplier };
		__instance._text.color = color;
		__instance._maxCutDistanceScoreIndicator.color = color;
		return false;
	}

	private static readonly MaterialPropertyBlock EmptyPropertyBlock = new();

	[AffinityPrefix]
	[AffinityPatch(typeof(FlyingScoreEffect), nameof(FlyingScoreEffect.HandleCutScoreBufferDidChange))]
	internal bool HandleCutScoreBufferDidChange(FlyingScoreEffect __instance, CutScoreBuffer cutScoreBuffer)
	{
		if (!config.DoIntermediateUpdates)
		{
			return false;
		}

		var judgmentDetails = new JudgmentDetails(cutScoreBuffer);
		var (text, color) = config.Judge(in judgmentDetails);
		__instance._text.text = text;
		__instance._color = color;

		return false;
	}

	[AffinityPrefix]
	[AffinityPatch(typeof(FlyingScoreEffect), nameof(FlyingScoreEffect.HandleCutScoreBufferDidFinish))]
	internal void HandleCutScoreBufferDidFinish(FlyingScoreEffect __instance, CutScoreBuffer cutScoreBuffer)
	{
		var judgmentDetails = new JudgmentDetails(cutScoreBuffer);
		var (text, color) = config.Judge(in judgmentDetails);
		__instance._text.text = text;
		__instance._color = color;
	}
}