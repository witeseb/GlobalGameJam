using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Render-pipeline settings for the showcase panel. URP asset settings and the quality level
// belong to the project, so the first change to each asset saves its values and Restore()
// (called when the showcase closes) puts them back: playing with the panel never changes
// the project's settings.
public class ShowcaseGraphics
{
	struct AssetState
	{
		public float shadowDistance;
		public int cascades;
		public int mainShadowResolution;
		public int additionalShadowResolution;
		public float renderScale;
		public int msaa;
		public bool hdr;
	}

	readonly Dictionary<UniversalRenderPipelineAsset, AssetState> saved = new Dictionary<UniversalRenderPipelineAsset, AssetState>();
	readonly int savedQuality = QualitySettings.GetQualityLevel();

	public UniversalRenderPipelineAsset Asset => GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
	public bool HasAsset => Asset != null;

	UniversalRenderPipelineAsset Writable()
	{
		var asset = Asset;
		if (asset != null && !saved.ContainsKey(asset))
		{
			saved[asset] = new AssetState
			{
				shadowDistance = asset.shadowDistance,
				cascades = asset.shadowCascadeCount,
				mainShadowResolution = asset.mainLightShadowmapResolution,
				additionalShadowResolution = asset.additionalLightsShadowmapResolution,
				renderScale = asset.renderScale,
				msaa = asset.msaaSampleCount,
				hdr = asset.supportsHDR,
			};
		}
		return asset;
	}

	public float ShadowDistance
	{
		get => HasAsset ? Asset.shadowDistance : 0f;
		set { var a = Writable(); if (a != null) a.shadowDistance = value; }
	}

	public int ShadowCascades
	{
		get => HasAsset ? Asset.shadowCascadeCount : 1;
		set { var a = Writable(); if (a != null) a.shadowCascadeCount = Mathf.Clamp(value, 1, 4); }
	}

	// Main light shadow map size; extra lights (the ceiling lights) get the same.
	public int ShadowResolution
	{
		get => HasAsset ? Asset.mainLightShadowmapResolution : 0;
		set
		{
			var a = Writable();
			if (a == null)
				return;
			a.mainLightShadowmapResolution = value;
			a.additionalLightsShadowmapResolution = value;
		}
	}

	public float RenderScale
	{
		get => HasAsset ? Asset.renderScale : 1f;
		set { var a = Writable(); if (a != null) a.renderScale = Mathf.Clamp(value, 0.1f, 2f); }
	}

	public int Msaa
	{
		get => HasAsset ? Asset.msaaSampleCount : 1;
		set { var a = Writable(); if (a != null) a.msaaSampleCount = value; }
	}

	public bool Hdr
	{
		get => HasAsset && Asset.supportsHDR;
		set { var a = Writable(); if (a != null) a.supportsHDR = value; }
	}

	public int QualityLevel
	{
		get => QualitySettings.GetQualityLevel();
		set => QualitySettings.SetQualityLevel(value, true);
	}

	// URP's Rendering Debugger (material views, overdraw, lighting only...). Editor and development builds.
	public bool DebuggerOpen
	{
		get => DebugManager.instance.displayRuntimeUI;
		set => DebugManager.instance.displayRuntimeUI = value;
	}

	public void Restore()
	{
		foreach (var pair in saved)
		{
			var a = pair.Key;
			if (a == null)
				continue;
			var s = pair.Value;
			a.shadowDistance = s.shadowDistance;
			a.shadowCascadeCount = s.cascades;
			a.mainLightShadowmapResolution = s.mainShadowResolution;
			a.additionalLightsShadowmapResolution = s.additionalShadowResolution;
			a.renderScale = s.renderScale;
			a.msaaSampleCount = s.msaa;
			a.supportsHDR = s.hdr;
		}
		saved.Clear();

		if (QualitySettings.GetQualityLevel() != savedQuality)
			QualitySettings.SetQualityLevel(savedQuality, true);
		DebugManager.instance.displayRuntimeUI = false;
	}
}
