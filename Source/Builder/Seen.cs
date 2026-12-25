using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FreeBuildIVA.Builder
{
	// The game's little pictures all have a different empty edge, and some have a shadow on one side. Lining up the pictures
	// leaves the icons crooked, so this finds out which part of one can be seen and lines that up.
	public static class Seen
	{
		const int Size = 64;
		static readonly Dictionary<string, Rect> known = new Dictionary<string, Rect>();

		// A theme can have changed the pictures since
		public static void Forget() { known.Clear(); }

		// From 0 to 1, as a part of the whole picture
		public static Rect Part(Texture texture, Rect piece)
		{
			Rect whole = new Rect(0, 0, 1, 1);
			if (texture == null || piece.width <= 0 || piece.height <= 0) return whole;
			string key = texture.GetInstanceID() + " " + piece;
			Rect part;
			if (known.TryGetValue(key, out part)) return part;
			RenderTexture before = RenderTexture.active, small = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32);
			Graphics.Blit(texture, small, new Vector2(piece.width / texture.width, piece.height / texture.height), new Vector2(piece.x / texture.width, piece.y / texture.height));
			RenderTexture.active = small;
			Texture2D copy = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
			copy.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
			RenderTexture.active = before;
			RenderTexture.ReleaseTemporary(small);
			Color32[] dots = copy.GetPixels32();
			Object.Destroy(copy);
			int left = Size, right = -1, low = Size, high = -1;
			for (int y = 0; y < Size; ++y)
				for (int x = 0; x < Size; ++x)
				{
					if (dots[y * Size + x].a < 160) continue; // shadows are fainter than this
					left = Mathf.Min(left, x);
					right = Mathf.Max(right, x);
					low = Mathf.Min(low, y);
					high = Mathf.Max(high, y);
				}
			part = right - left < 4 || high - low < 4 ? whole : Rect.MinMaxRect(left / (float)Size, low / (float)Size, (right + 1) / (float)Size, (high + 1) / (float)Size);
			return known[key] = part;
		}

		public static Rect Part(Sprite sprite)
		{
			if (sprite == null) return new Rect(0, 0, 1, 1);
			Rect piece = sprite.textureRect, part = Part(sprite.texture, piece);
			Vector2 start = sprite.textureRectOffset, size = sprite.rect.size;
			return new Rect((start.x + part.x * piece.width) / size.x, (start.y + part.y * piece.height) / size.y, part.width * piece.width / size.x, part.height * piece.height / size.y);
		}

		// Makes the part that can be seen as big as fits in "wide" by "high", with its middle at "at" from the middle of the parent
		public static void Fit(Image image, Sprite sprite, float wide, float high, Vector2 at = default(Vector2))
		{
			if (sprite == null) return;
			image.preserveAspect = false;
			Fit(image.rectTransform, Part(sprite), sprite.rect.size, wide, high, at);
		}

		public static void Fit(RawImage image, float wide, float high, Vector2 at = default(Vector2))
		{
			Texture texture = image.texture;
			if (texture != null) Fit(image.rectTransform, Part(texture, new Rect(0, 0, texture.width, texture.height)), new Vector2(texture.width, texture.height), wide, high, at);
		}

		static void Fit(RectTransform area, Rect part, Vector2 size, float wide, float high, Vector2 at)
		{
			float scale = Mathf.Min(wide / (part.width * size.x), high / (part.height * size.y));
			size *= scale;
			at -= Vector2.Scale(part.center - Vector2.one * 0.5f, size);
			area.Hang(Vector2.one * 0.5f, at.x, at.y, size.x, size.y);
		}
	}
}
