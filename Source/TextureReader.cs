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

			RenderTexture before = RenderTexture.active, small = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32);
			Texture2D copy = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
			try
			{
				Graphics.Blit(texture, small);
				RenderTexture.active = small;
				copy.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
				picture = new Picture { Width = Size, Height = Size, Pixels = copy.GetPixels32() };
			}
			catch (System.Exception e)
			{
				// the join still works without it, it just can't match the pattern
				OpenDoorways.Log("couldn't read the texture " + texture.name + ": " + e.Message);
			}
			finally
			{
				RenderTexture.active = before;
				RenderTexture.ReleaseTemporary(small);
				Object.Destroy(copy);
			}
			pictures.Add(texture, picture);
			return picture;
		}
	}
}
