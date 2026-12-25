using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Something that's still being built: you can see through it until it's done
	public class Site : MonoBehaviour
	{
		public Device Device;

		static Material look;
		readonly Dictionary<Renderer, Material[]> usual = new Dictionary<Renderer, Material[]>();
		float next;

		static Material Look
		{
			get
			{
				if (look != null) return look;
				// one with light and shine on it, or it's just a flat patch of blue
				Shader shader = Shader.Find("KSP/Alpha/Translucent Specular") ?? Shader.Find("KSP/Alpha/Translucent") ?? Shader.Find("KSP/Alpha/Unlit Transparent");
				look = new Material(shader) { mainTexture = Texture2D.whiteTexture, renderQueue = 3000 };
				if (look.HasProperty("_Opacity")) look.SetFloat("_Opacity", 1);
				return look;
			}
		}

		void Start()
		{
			foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
			{
				usual[renderer] = renderer.sharedMaterials;
				Material[] ghosts = new Material[renderer.sharedMaterials.Length];
				for (int i = 0; i < ghosts.Length; ++i) ghosts[i] = Look;
				renderer.sharedMaterials = ghosts;
			}
			Update();
		}

		void Update()
		{
			if (Time.unscaledTime < next) return;
			next = Time.unscaledTime + 0.2f;
			if (Device.IsBuilt)
			{
				foreach (KeyValuePair<Renderer, Material[]> pair in usual) if (pair.Key != null) { pair.Key.sharedMaterials = pair.Value; pair.Key.SetPropertyBlock(null); }
				Destroy(this);
				return;
			}
			MaterialPropertyBlock block = new MaterialPropertyBlock();
			block.SetColor("_Color", new Color(0.55f, 0.8f, 1, 0.4f + 0.4f * (float)Device.Done));
			foreach (Renderer renderer in usual.Keys) if (renderer != null) renderer.SetPropertyBlock(block);
		}
	}
}
