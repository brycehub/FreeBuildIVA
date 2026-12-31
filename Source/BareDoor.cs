// The sliding doors have no handle and no hinges, but the picture on them still shows where those were: hinge plates, and a little square
// with a circle in it that looks just like a button. This paints them over, in a copy, with the bare bit of door above or below.

using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	static class BareDoor
	{
		// where, as a part of the picture (x, y, width, height), and how far up or down the bare bit is
		static readonly KeyValuePair<Rect, float>[] patches =
		{
			Patch(0.449f, 0.579f, 0.4965f, 0.631f, -0.08f), Patch(0.882f, 0.592f, 0.9295f, 0.643f, -0.08f), // the squares
			Patch(0.606f, 0.398f, 0.7225f, 0.505f, 0.12f), Patch(0.606f, 0.722f, 0.7225f, 0.829f, -0.122f), // the hinge plates on the door
			Patch(0.521f, 0.374f, 0.556f, 0.506f, 0.14f), Patch(0.521f, 0.708f, 0.556f, 0.84f, -0.16f), // and on the frame
		};
		const float Soft = 0.004f;
		static readonly Dictionary<Texture, Texture> bare = new Dictionary<Texture, Texture>();

		static KeyValuePair<Rect, float> Patch(float left, float low, float right, float high, float from) { return new KeyValuePair<Rect, float>(Rect.MinMaxRect(left, low, right, high), from); }

		public static void Paint(Renderer look)
		{
			if (look == null || look.sharedMaterial == null || look.sharedMaterial.mainTexture == null || !look.sharedMaterial.mainTexture.name.EndsWith("Hatches/IVA/IVAHatch2")) return; // it's only right for this picture
			Material own = look.material;
			own.mainTexture = Bare(own.mainTexture);
			if (own.HasProperty("_BumpMap") && own.GetTexture("_BumpMap") != null) own.SetTexture("_BumpMap", Bare(own.GetTexture("_BumpMap")));
		}

		// How much lighter the picture is in the five rows from here on than where the bare bit comes from, for every column
		static Color[] Shade(Color32[] picture, int wide, int row, int from)
		{
			const int around = 8;
			Color[] each = new Color[wide], smooth = new Color[wide];
			for (int x = 0; x < wide; ++x)
				for (int y = row; y < row + 5; ++y) each[x] += ((Color)picture[y * wide + x] - (Color)picture[y * wide + x + from]) / 5;
			for (int x = around; x < wide - around; ++x)
				for (int k = -around; k <= around; ++k) smooth[x] += each[x + k] / (around * 2 + 1);
			return smooth;
		}

		static Texture Bare(Texture picture)
		{
			Texture done;
			if (bare.TryGetValue(picture, out done) && done != null) return done;
			if (bare.ContainsValue(picture)) return picture;
			int wide = picture.width, high = picture.height;
			// the game keeps no copy of it that can be read, so it's drawn first
			RenderTexture before = RenderTexture.active, drawn = RenderTexture.GetTemporary(wide, high, 0, RenderTextureFormat.ARGB32);
			Graphics.Blit(picture, drawn);
			RenderTexture.active = drawn;
			Texture2D copy = new Texture2D(wide, high, TextureFormat.ARGB32, true) { name = picture.name, wrapMode = picture.wrapMode, filterMode = picture.filterMode, anisoLevel = picture.anisoLevel };
			copy.ReadPixels(new Rect(0, 0, wide, high), 0, 0);
			RenderTexture.active = before;
			RenderTexture.ReleaseTemporary(drawn);
			Color32[] old = copy.GetPixels32(), now = (Color32[])old.Clone();
			foreach (KeyValuePair<Rect, float> patch in patches)
			{
				Rect at = patch.Key;
				int from = Mathf.RoundToInt(patch.Value * high) * wide;
				Color[] under = Shade(old, wide, Mathf.CeilToInt(at.yMin * high) - 5, from), over = Shade(old, wide, Mathf.CeilToInt(at.yMax * high), from);
				for (int y = Mathf.CeilToInt(at.yMin * high); y < at.yMax * high; ++y)
					for (int x = Mathf.CeilToInt(at.xMin * wide); x < at.xMax * wide; ++x)
					{
						float u = (float)x / wide, v = (float)y / high;
						float inside = Mathf.Min(Mathf.Min(u - at.xMin, at.xMax - u), Mathf.Min(v - at.yMin, at.yMax - v));
						int i = y * wide + x;
						Color like = (Color)old[i + from] + Color.Lerp(under[x], over[x], (v - at.yMin) / at.height);
						now[i] = Color.Lerp(old[i], like, inside / Soft);
					}
			}
			copy.SetPixels32(now);
			copy.Apply(true);
			copy.Compress(true);
			copy.Apply(false, true);
			return bare[picture] = copy;
		}
	}
}
