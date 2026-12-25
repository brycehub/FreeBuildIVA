using System;
using KSP.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FreeBuildIVA.Builder
{
	public enum Look { Window, Box, Button, Field, List, ScrollTrack, ScrollThumb }

	// Small pieces the panel is made of. All pictures and colours are the game's own, from the skin its windows use, so
	// themes that replace those change this as well.
	public static class Ui
	{
		static UISkinDef Skin { get { return UISkinManager.defaultSkin ?? HighLogic.UISkin; } }

		// The usual window is see-through, which is hard to read in front of a cabin. The main menu has a solid one.
		static UIStyle Solid
		{
			get
			{
				UISkinDef menu = UISkinManager.GetSkin("MainMenuSkin");
				return menu != null && menu.window != null && menu.window.normal != null && menu.window.normal.background != null ? menu.window : Skin.window;
			}
		}

		public static UIStyle Buttons { get { return Skin.button; } }
		public static UIStyle Lamps { get { return Skin.toggle; } }

		static UIStyle StyleOf(Look look)
		{
			switch (look)
			{
				case Look.Window: return Solid;
				case Look.Button: return Skin.button;
				case Look.Field: return Skin.textField;
				case Look.List: return Skin.scrollView;
				case Look.ScrollTrack: return Skin.verticalScrollbar;
				case Look.ScrollThumb: return Skin.verticalScrollbarThumb;
				default: return Skin.box;
			}
		}

		public static Color Accent { get { return Skin.window.normal.textColor; } }
		public static Color Text { get { return Skin.textArea.normal.textColor; } }
		public static Color Dim { get { Color text = Text; return new Color(text.r * 0.72f, text.g * 0.72f, text.b * 0.72f, 1); } }
		public static Color Typed { get { return Skin.textField.normal.textColor; } }
		public static readonly Color Warning = new Color(1, 0.45f, 0.35f, 1);

		// For parts of a text
		public static string Bright(string text) { return "<color=#" + ColorUtility.ToHtmlStringRGB(Accent) + ">" + text + "</color>"; }
		public static string Faint(string text) { return "<color=#" + ColorUtility.ToHtmlStringRGB(Dim) + ">" + text + "</color>"; }

		// What a chosen button looks like. The pressed-in picture of some themes can't be told from the window behind it, and the
		// lit one of others is too bright for the coloured text.
		public static UIStyleState Chosen
		{
			get
			{
				UIStyleState lit = Skin.button.highlight, pressed = Skin.button.active;
				if (lit == null || lit.background == null || pressed == null || pressed.background == null) return lit;
				if (chosenFor != lit.background.texture) { chosenFor = lit.background.texture; isLitDark = Brightness(lit.background) < 0.42f; }
				return isLitDark ? lit : pressed;
			}
		}

		static Texture chosenFor;
		static bool isLitDark;

		public static void LookAgain() { chosenFor = null; }

		// Of the middle of a picture, 0 to 1. Most can't be read directly, so it goes by way of the graphics card.
		static float Brightness(Sprite sprite)
		{
			const int Size = 8;
			Rect part = sprite.textureRect;
			Vector2 whole = new Vector2(sprite.texture.width, sprite.texture.height), scale = new Vector2(part.width * 0.5f / whole.x, part.height * 0.5f / whole.y), offset = new Vector2((part.x + part.width * 0.25f) / whole.x, (part.y + part.height * 0.25f) / whole.y);
			RenderTexture before = RenderTexture.active, small = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32);
			Graphics.Blit(sprite.texture, small, scale, offset);
			RenderTexture.active = small;
			Texture2D copy = new Texture2D(Size, Size, TextureFormat.RGB24, false);
			copy.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
			RenderTexture.active = before;
			RenderTexture.ReleaseTemporary(small);
			float sum = 0;
			foreach (Color c in copy.GetPixels()) sum += c.grayscale;
			UnityEngine.Object.Destroy(copy);
			return sum / (Size * Size);
		}

		// Puts the game's picture on something. The plain one below is only for when the game has none.
		public static void Dress(Image image, UIStyleState state)
		{
			Sprite sprite = state == null ? null : state.background;
			image.sprite = sprite ?? Round;
			image.type = image.sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
			image.color = sprite != null ? Color.white : new Color(0.15f, 0.165f, 0.185f, 0.95f);
		}

		static Sprite round;

		public static Sprite Round
		{
			get
			{
				if (round != null) return round;
				const int size = 24, radius = 5;
				Texture2D texture = new Texture2D(size, size, TextureFormat.ARGB32, false) { wrapMode = TextureWrapMode.Clamp };
				for (int y = 0; y < size; ++y)
				{
					for (int x = 0; x < size; ++x)
					{
						float dx = Mathf.Max(0, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius))), dy = Mathf.Max(0, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
						texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f)));
					}
				}
				texture.Apply();
				round = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, Vector4.one * (radius + 1));
				return round;
			}
		}

		// With the game's own sign
		public static string Funds(float cost) { return "<sprite=\"CurrencySpriteAsset\" name=\"Funds\" tint=1> " + Bright(cost.ToString("#,0")); }

		public static string Warn(string text) { return "<color=#" + ColorUtility.ToHtmlStringRGB(Warning) + ">" + text + "</color>"; }

		public static RectTransform Area(Transform parent, string name)
		{
			GameObject holder = new GameObject(name, typeof(RectTransform)) { layer = 5 };
			RectTransform area = (RectTransform)holder.transform;
			area.SetParent(parent, false);
			return area;
		}

		// Pins to the parent's edges with these distances
		public static RectTransform Fill(this RectTransform area, float left = 0, float top = 0, float right = 0, float bottom = 0)
		{
			area.anchorMin = Vector2.zero;
			area.anchorMax = Vector2.one;
			area.offsetMin = new Vector2(left, bottom);
			area.offsetMax = new Vector2(-right, -top);
			return area;
		}

		// A fixed size, hung from a corner or edge of the parent
		public static RectTransform Hang(this RectTransform area, Vector2 corner, float x, float y, float width, float height)
		{
			area.anchorMin = area.anchorMax = area.pivot = corner;
			area.sizeDelta = new Vector2(width, height);
			area.anchoredPosition = new Vector2(x, y);
			return area;
		}

		public static Image Box(Transform parent, string name, Look look)
		{
			Image image = Area(parent, name).gameObject.AddComponent<Image>();
			Dress(image, StyleOf(look).normal);
			return image;
		}

		public static Image Plain(Transform parent, string name, Color color)
		{
			Image image = Area(parent, name).gameObject.AddComponent<Image>();
			image.color = color;
			return image;
		}

		public static TextMeshProUGUI Label(Transform parent, string text, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
		{
			TextMeshProUGUI label = Area(parent, "text").gameObject.AddComponent<TextMeshProUGUI>();
			label.font = UISkinManager.TMPFont;
			label.fontSize = size;
			label.color = color;
			label.alignment = align;
			label.raycastTarget = false;
			label.enableWordWrapping = false;
			label.overflowMode = TextOverflowModes.Ellipsis;
			label.text = text;
			return label;
		}

		public static Press Button(Transform parent, string text, float size, Action action)
		{
			Image image = Box(parent, "button " + text, Look.Button);
			Press press = image.gameObject.AddComponent<Press>();
			press.Back = image;
			press.Click = action;
			press.Label = Label(image.transform, text, size, Text, TextAlignmentOptions.Center);
			press.Label.rectTransform.Fill(4, 0, 4, 0);
			press.Paint();
			return press;
		}

		// One of the hangar's own pieces, or something plain from the game's skin if that one isn't in memory
		public static Image Piece(Transform parent, string name, string sprite, Look otherwise, Image.Type type = Image.Type.Simple)
		{
			Image image = Box(parent, name, otherwise);
			Sprite found = Hangar.Tool(sprite);
			if (found == null) return image;
			image.sprite = found;
			image.type = type;
			image.color = Color.white;
			return image;
		}

		// A button that's all picture. The names are the hangar's: as it is, under the mouse, when on, and when it can't be used.
		// Without those it's a plain button with the text on it.
		public static Press Icon(Transform parent, string text, Action action, string normal, string over, string on, string off)
		{
			Press press = Button(parent, text, 13, action);
			Sprite usual = Hangar.Tool(normal);
			if (usual == null) return press;
			press.Faces = new[] { usual, Hangar.Tool(over) ?? usual, Hangar.Tool(on) ?? usual, Hangar.Tool(off) ?? usual };
			press.HasSeparateOver = Hangar.Tool(over) != null;
			press.Back.sprite = null;
			press.Back.color = new Color(0, 0, 0, 0.004f); // this only feels the mouse
			press.Back = Picture(press.transform);
			press.Label.gameObject.SetActive(false);
			press.Paint();
			return press;
		}

		// The hangar's round buttons, with a sign on it that shows whether it's on
		public static Press Knob(Transform parent, string text, Action action, string on, string off)
		{
			Press press = Icon(parent, text, action, "EditorButtons_Symmetry_norm_0", "EditorButtons_Symmetry_hover_0", null, "EditorButtons_Symmetry_disabled_0");
			press.IsSwitch = true;
			Sprite lit = on == null ? null : Hangar.Tool(on), dark = off == null ? null : Hangar.Tool(off);
			if (press.Faces != null && lit != null && dark != null)
			{
				press.LampOn = lit;
				press.LampOff = dark;
				press.Lamp = Picture(press.transform);
			}
			else if (press.Faces == null)
			{
				press.IsSwitch = false; // plain, so the button itself has to show it
			}
			press.Paint();
			return press;
		}

		static Image Picture(Transform parent)
		{
			Image image = Area(parent, "picture").Fill().gameObject.AddComponent<Image>();
			image.raycastTarget = false;
			return image;
		}
	}

	// A button that also works for picking things out of the list
	public class Press : MonoBehaviour, IPointerDownHandler, IPointerEnterHandler, IPointerExitHandler
	{
		public Image Back;
		public TextMeshProUGUI Label;
		public Action Click, Enter, Exit;
		public Image Lamp;
		public Sprite LampOn, LampOff; // the game's little lights if there are none
		public float LampOnSize, LampOffSize;
		public bool IsSwitch; // then only the lamp shows it's on, not the whole button
		public Color? Ink; // text in another colour than usual
		public Sprite[] Faces; // normal, under the mouse, on, off: a button that's all picture
		public bool HasSeparateOver;
		public Color Tint = Color.white;
		public RawImage Sign; // a picture on top
		public Action<RawImage, bool> ShowSign; // says what it looks like when on or not
		public string Tip;

		bool isOver, isLit, isOff;
		public bool IsOver { get { return isOver; } }

		public bool IsLit { get { return isLit; } set { if (isLit != value) { isLit = value; Paint(); } } }
		public bool IsOff { get { return isOff; } set { if (isOff != value) { isOff = value; Paint(); } } }

		public void Paint()
		{
			UIStyle style = Ui.Buttons;
			bool isIn = isLit && !IsSwitch, isBright = isOver && !isOff;
			if (Sign != null && ShowSign != null) ShowSign(Sign, isLit);
			if (Faces != null)
			{
				Back.sprite = Faces[isOff ? 3 : isIn ? 2 : isBright ? 1 : 0];
				Back.type = Image.Type.Simple;
				Color tint = Tint;
				if (!HasSeparateOver && !isBright && !isIn) { tint.r *= 0.86f; tint.g *= 0.86f; tint.b *= 0.86f; }
				Back.color = tint;
			}
			else if (Back != null) Ui.Dress(Back, isIn ? Ui.Chosen : isBright ? style.highlight : style.normal);
			if (Lamp != null && LampOn == null) Ui.Dress(Lamp, isLit ? Ui.Lamps.active : Ui.Lamps.normal);
			else if (Lamp != null)
			{
				Lamp.sprite = isLit ? LampOn : LampOff;
				Lamp.color = isOff ? new Color(1, 1, 1, 0.35f) : Color.white;
				float size = isLit ? LampOnSize : LampOffSize;
				if (size > 0) Seen.Fit(Lamp, Lamp.sprite, size, size);
			}
			if (Label == null) return;
			Color color = Ink ?? (isIn ? Ui.Accent : isBright ? style.highlight.textColor : style.normal.textColor);
			if (isOff) color.a *= 0.35f;
			Label.color = color;
		}

		public void OnPointerDown(PointerEventData data)
		{
			if (data.button == PointerEventData.InputButton.Left && !isOff && Click != null) Click();
		}

		public void OnPointerEnter(PointerEventData data) { isOver = true; Paint(); if (Enter != null) Enter(); }
		public void OnPointerExit(PointerEventData data) { isOver = false; Paint(); if (Exit != null) Exit(); }
		void OnDisable() { isOver = false; }
	}
}
