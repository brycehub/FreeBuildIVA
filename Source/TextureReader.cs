// Gets a small copy of a texture that the background thread can look at. KSP keeps most textures on the graphics card
// only, so this draws them to a small image first and reads that back.

using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	static class TextureReader
	{
		const int Size = 256;
		static readonly Dictionary<Texture, Picture> pictures = new Dictionary<Texture, Picture>();

		public static Picture Read(Material material)
		{
			Texture texture = material != null && material.HasProperty("_MainTex") ? material.mainTexture : null;
			if (texture == null) return null;
			Picture picture;
			if (pictures.TryGetValue(texture, out picture)) return picture;

			picture = Copy(texture, Size);
			pictures.Add(texture, picture);
			return picture;
		}

		// A material with everything it takes to paint something that looks the same. Null if that can't be read.
		public static Sheet ReadSheet(Material material)
		{
			const int Sharp = 1024;
			Texture main = material != null && material.HasProperty("_MainTex") ? material.mainTexture : null;
			Sheet sheet = main == null ? null : new Sheet { Main = Copy(main, Mathf.Min(Sharp, Mathf.Max(main.width, main.height))) };
			if (sheet == null || sheet.Main == null) return null;
			if (material.HasProperty("_Color")) sheet.Tint = Plain(material.GetColor("_Color"));
			Texture light = material.HasProperty("_LightMap") && material.HasProperty("_LightColor1") && material.HasProperty("_LightColor2") ? material.GetTexture("_LightMap") : null;
			if (light == null) return sheet;
			sheet.Light = Copy(light, Mathf.Min(Sharp, Mathf.Max(light.width, light.height)));
			if (material.HasProperty("_Occlusion")) sheet.Shade = material.GetFloat("_Occlusion");
			sheet.Lamp1 = Plain(material.GetColor("_LightColor1"));
			sheet.Lamp2 = Plain(material.GetColor("_LightColor2"));
			return sheet;
		}

		static Vector3 Plain(Color colour) { return new Vector3(colour.r, colour.g, colour.b); }

		static Picture Copy(Texture texture, int size)
		{
			RenderTexture before = RenderTexture.active, small = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
			Texture2D copy = new Texture2D(size, size, TextureFormat.RGBA32, false);
			try
			{
				Graphics.Blit(texture, small);
				RenderTexture.active = small;
				copy.ReadPixels(new Rect(0, 0, size, size), 0, 0);
				return new Picture { Width = size, Height = size, Pixels = copy.GetPixels32() };
			}
			catch (System.Exception e)
			{
				// the join still works without it, it just can't match the pattern
				OpenDoorways.Log("couldn't read the texture " + texture.name + ": " + e.Message);
				return null;
			}
			finally
			{
				RenderTexture.active = before;
				RenderTexture.ReleaseTemporary(small);
				Object.Destroy(copy);
			}
		}
	}
}
