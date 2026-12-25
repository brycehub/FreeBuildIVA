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
				Shader shader = Shader.Find("KSP/Alpha/Unlit Transparent") ?? Shader.Find("KSP/Alpha/Translucent");
				look = new Material(shader) { mainTexture = Texture2D.whiteTexture, renderQueue = 3000 };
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
			block.SetColor("_Color", new Color(0.55f, 0.8f, 1, 0.18f + 0.5f * (float)Device.Done));
			foreach (Renderer renderer in usual.Keys) if (renderer != null) renderer.SetPropertyBlock(block);
		}
	}
}
