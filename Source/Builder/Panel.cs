using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FreeBuildIVA.Builder
{
	// Everything on screen while editing: the parts list on the left, tools on top, help at the bottom
	public class Panel
	{
		const float Side = 46, Width = Side + 8 + 268 + 6 + 14 + 6, FootHigh = 68, BarHigh = 18, HangHigh = 36, SeatsEnd = HangHigh + 48, CellSize = 86, CellHigh = 108, Gap = 5, RowHigh = CellHigh + Gap;
		const float HeadHigh = 112;
		const int Across = 3;
		readonly float waysAt = SeatsEnd; // the doorways go below the buttons for testing, if those are there
		readonly Press instant, bankroll;

		class Slot
		{
			public GameObject Body;
			public RectTransform Place;
			public RawImage Picture;
			public Press Press;
			public Entry Entry;
		}

		readonly Session session;
		readonly GameObject root;
		readonly Icons icons;
		readonly List<Slot> slots = new List<Slot>();
		readonly List<Entry> shown = new List<Entry>();
		readonly Dictionary<string, Press> categories = new Dictionary<string, Press>();
		readonly RectTransform left, top, card, content, view;
		readonly ScrollRect scroll;
		readonly TMP_InputField search;
		readonly TextMeshProUGUI count, hint, cardTitle, cardInfo, room, seats, toast, bubbleText;
		readonly Image shield;
		readonly RectTransform bubble, waysBox, modList, modView, modContent;
		readonly Press modButton;
		readonly List<WayRow> wayRows = new List<WayRow>();
		readonly Press place, move, turn, snap, mirror, lamp, gravity, undo, redo;
		string category = Catalog.Seats, searched = "";
		bool wasReady;
		int version;
		float toastUntil;
		Slot over;

		public Panel(Session session, Icons icons)
		{
			this.session = session;
			this.icons = icons;
			Hangar.Look();
			Seen.Forget();
			Ui.LookAgain();
			root = new GameObject("InteriorBuilder panel");
			Canvas canvas = root.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.sortingOrder = 500;
			CanvasScaler scaler = root.AddComponent<CanvasScaler>();
			scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			scaler.referenceResolution = new Vector2(1920, 1080) / Mathf.Clamp(GameSettings.UI_SCALE, 0.7f, 1.6f);
			scaler.matchWidthOrHeight = 1;
			root.AddComponent<GraphicRaycaster>();

			// covers the view while carrying something, so that the wheel turns it instead of zooming the camera
			shield = Ui.Plain(root.transform, "shield", new Color(0, 0, 0, 0.002f));
			shield.rectTransform.Fill();
			shield.gameObject.SetActive(false);

			// ---- parts list ----
			left = Ui.Piece(root.transform, "list", "PartListBackground", Look.Window).rectTransform;
			left.anchorMin = Vector2.zero;
			left.anchorMax = new Vector2(0, 1);
			left.pivot = new Vector2(0, 0.5f);
			left.sizeDelta = new Vector2(Width, 0);
			left.anchoredPosition = Vector2.zero;

			RectTransform head = Ui.Area(left, "head");
			head.anchorMin = new Vector2(0, 1);
			head.anchorMax = Vector2.one;
			head.pivot = new Vector2(0.5f, 1);
			head.sizeDelta = new Vector2(0, HeadHigh);
			head.anchoredPosition = Vector2.zero;
			search = MakeSearch(head);
			modButton = Ui.Button(head, "", 14, ToggleMods);
			modButton.Label.alignment = TextAlignmentOptions.Left;
			modButton.Label.rectTransform.Fill(10, 0, 8, 0);
			((RectTransform)modButton.transform).Hang(new Vector2(0, 1), 8, -48, Width - 16, 28);
			sort = Ui.Label(head, "", 15, Ui.Text);
			sort.rectTransform.Hang(new Vector2(0, 1), Side + 8, -84, 170, 24);
			count = Ui.Label(head, "", 14, Ui.Dim, TextAlignmentOptions.Right);
			count.rectTransform.Hang(Vector2.one, -26, -84, 130, 24);

			RectTransform column = Ui.Piece(left, "categories", "edcat_bg", Look.Box, Image.Type.Tiled).rectTransform;
			column.anchorMin = Vector2.zero;
			column.anchorMax = new Vector2(0, 1);
			column.pivot = new Vector2(0, 1);
			column.sizeDelta = new Vector2(Side, -HeadHigh + 28 - FootHigh);
			column.anchoredPosition = new Vector2(0, 28 - HeadHigh);
			float y = -2;
			foreach (string name in Catalog.Categories)
			{
				string chosen = name;
				Press button = Ui.Icon(column, name, () => Choose(chosen), "edcat_btn_generic_normal", "edcat_btn_generic_over", "edcat_btn_generic_active", null);
				button.Label.gameObject.SetActive(false);
				button.Tint = new Color(0.604f, 0.784f, 0.878f, 1); // what the hangar's own part tabs have
				button.Sign = Ui.Area(button.transform, "picture").gameObject.AddComponent<RawImage>();
				button.Sign.raycastTarget = false;
				Vector2 middle = button.Faces == null ? Vector2.zero : Vector2.Scale(Seen.Part(button.Faces[0]).center - Vector2.one * 0.5f, new Vector2(Side, 43));
				button.ShowSign = (picture, isChosen) =>
				{
					Color tint;
					picture.texture = Hangar.Tab(chosen, isChosen, out tint);
					picture.color = tint;
					Seen.Fit(picture, 27, 27, middle);
				};
				button.Tip = name;
				button.Enter = () => ShowTip(button);
				button.Exit = HideTip;
				((RectTransform)button.transform).Hang(new Vector2(0, 1), 0, y, Side, 43);
				button.Paint();
				categories.Add(name, button);
				y -= 45;
			}

			Image back = Ui.Piece(left, "back", "panel4_5c626e_d_r124", Look.List, Image.Type.Sliced);
			if (Hangar.Tool("panel4_5c626e_d_r124") != null) back.color = new Color(1, 1, 1, 0.39f);
			back.rectTransform.Fill(Side + 4, HeadHigh, 22, FootHigh + 4);
			view = Ui.Area(left, "view").Fill(Side + 8, HeadHigh + 4, 26, FootHigh + 8);
			view.gameObject.AddComponent<RectMask2D>();
			Image catcher = view.gameObject.AddComponent<Image>(); // so the wheel works between the pictures too
			catcher.color = new Color(0, 0, 0, 0.004f);
			content = Ui.Area(view, "content");
			content.anchorMin = new Vector2(0, 1);
			content.anchorMax = Vector2.one;
			content.pivot = new Vector2(0, 1);
			content.sizeDelta = Vector2.zero;
			scroll = view.gameObject.AddComponent<ScrollRect>();
			scroll.viewport = view;
			scroll.content = content;
			scroll.horizontal = false;
			scroll.movementType = ScrollRect.MovementType.Clamped;
			scroll.scrollSensitivity = 60;
			scroll.inertia = false;
			scroll.verticalScrollbar = MakeScrollbar();
			scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
			scroll.onValueChanged.AddListener(moved => Refresh());

			// the list of mods, over the pictures when it's open
			modList = Ui.Box(left, "mods", Look.Window).rectTransform;
			modList.Fill(0, 80, 0, 0);
			modView = Ui.Area(modList, "view").Fill(8, 8, 8, 8);
			modView.gameObject.AddComponent<RectMask2D>();
			Image modCatcher = modView.gameObject.AddComponent<Image>();
			modCatcher.color = new Color(0, 0, 0, 0.004f);
			modContent = Ui.Area(modView, "content");
			modContent.anchorMin = new Vector2(0, 1);
			modContent.anchorMax = Vector2.one;
			modContent.pivot = new Vector2(0, 1);
			ScrollRect modScroll = modView.gameObject.AddComponent<ScrollRect>();
			modScroll.viewport = modView;
			modScroll.content = modContent;
			modScroll.horizontal = false;
			modScroll.movementType = ScrollRect.MovementType.Clamped;
			modScroll.scrollSensitivity = 60;
			modScroll.inertia = false;
			modList.gameObject.SetActive(false);

			// ---- below the list, like the hangar's ----
			RectTransform foot = Ui.Box(left, "foot", Look.Box).rectTransform;
			foot.anchorMin = Vector2.zero;
			foot.anchorMax = new Vector2(1, 0);
			foot.pivot = new Vector2(0.5f, 0);
			foot.sizeDelta = new Vector2(0, FootHigh);
			foot.anchoredPosition = Vector2.zero;
			help = Ui.Knob(foot, "?", () => isHelping = !isHelping, null, null);
			Place(help, foot, Middle, -124, Round, "Controls");
			help.Label.gameObject.SetActive(true);
			help.Label.transform.SetAsLastSibling();
			help.Label.fontSize = 27;
			help.Label.fontStyle = FontStyles.Bold;
			gravity = Ui.Icon(foot, "Gravity", session.ToggleGravity, "EditorButtons_viewOptions_CoM12_0", null, "EditorButtons_viewOptions_CoM02_0", null);
			Place(gravity, foot, Middle, -62, Round, "Gravity  " + Ui.Faint("Alt+G"));
			lamp = Ui.Knob(foot, "Lamp", session.ToggleLamp, null, null);
			Place(lamp, foot, Middle, 0, Round, "Lamp  " + Ui.Faint("L"));
			lamp.Sign = Ui.Area(lamp.transform, "bulb").gameObject.AddComponent<RawImage>();
			lamp.Sign.raycastTarget = false;
			lamp.Sign.texture = Hangar.Bulb;
			Seen.Fit(lamp.Sign, 25, 25);
			lamp.Sign.enabled = lamp.Faces != null && lamp.Sign.texture != null;
			lamp.ShowSign = (picture, isOn) => picture.color = isOn ? new Color(0.76f, 1, 0, 1) : new Color(0.42f, 0.47f, 0.40f, 1);
			lamp.Paint();
			snap = Ui.Knob(foot, "Snap", session.ToggleSnap, "angleSnaps_stateMap00", "angleSnaps_stateMap01");
			Place(snap, foot, Middle, 62, Round, "Snap  " + Ui.Faint("N"));
			mirror = Ui.Knob(foot, "Mirror", session.ToggleMirror, "EditorButtons_MirrorSymmetry_stateMap_1", "EditorButtons_MirrorSymmetry_stateMap_0");
			mirror.LampOnSize = Round * 0.58f;
			mirror.LampOffSize = Round * 0.32f; // that's one square instead of two
			Place(mirror, foot, Middle, 124, Round, "Mirror  " + Ui.Faint("M"));

			// ---- the bar across the top ----
			// A bit past the edge of the screen and behind the parts list, so that its rounded corners don't leave gaps there
			top = Ui.Box(root.transform, "tools", Look.Window).rectTransform;
			top.SetSiblingIndex(left.GetSiblingIndex());
			top.anchorMin = new Vector2(0, 1);
			top.anchorMax = Vector2.one;
			top.pivot = new Vector2(0.5f, 1);
			top.offsetMin = new Vector2(Width - Past, -BarHigh);
			top.offsetMax = new Vector2(Past, Past);
			// Everything hangs from it, in one line
			tools = Ui.Area(root.transform, "hanging").Hang(new Vector2(0, 1), Width, 0, 208, HangHigh);
			Vector2 start = new Vector2(0, 0.5f);
			place = Ui.Icon(tools, "Place", () => session.SetTool(Tools.Place), "UiElements_placeOff", null, "UiElements_placeOn", null);
			Place(place, tools, start, 10, Square, "Place  " + Ui.Faint("1"));
			move = Ui.Icon(tools, "Move", () => session.SetTool(Tools.Move), "UiElements_moveOff", null, "UiElements_moveOn", null);
			Place(move, tools, start, 46, Square, "Move  " + Ui.Faint("2"));
			turn = Ui.Icon(tools, "Rotate", () => session.SetTool(Tools.Turn), "UiElements_rotateOff", null, "UiElements_rotateOn", null);
			Place(turn, tools, start, 82, Square, "Rotate  " + Ui.Faint("3"));
			undo = Ui.Icon(tools, "Undo", session.Undo, "button_back_normal", "button_back_over", "button_back_active", "button_back_disabled");
			Place(undo, tools, start, 130, Square, "Undo  " + Ui.Faint("Ctrl+Z"));
			redo = Ui.Icon(tools, "Redo", session.Redo, "button_next_normal", "button_next_over", "button_next_active", "button_next_disabled");
			Place(redo, tools, start, 166, Square, "Redo  " + Ui.Faint("Ctrl+Y"));
			RectTransform corner = Ui.Area(root.transform, "corner").Hang(Vector2.one, 0, 0, Square + 20, Square);
			done = Ui.Icon(corner, "Done", session.Close, "EditorButtons_exit_0", "EditorButtons_exit_1", "EditorButtons_exit_2", "EditorButtons_exit_3");
			Place(done, corner, Middle, 0, Square, "Done  " + Ui.Faint("Esc"));
			if (done.Faces != null)
			{
				// Its top in line with the other icons, whatever shape the theme gives it
				RectTransform sign = done.Back.rectTransform;
				sign.anchoredPosition += new Vector2(0, (Square - Seen.Part(done.Faces[0]).height * sign.sizeDelta.y) / 2 - (HangHigh - Square) / 2);
			}

			// which cabin
			cabin = Ui.Box(root.transform, "cabin", Look.Window).rectTransform;
			cabin.Hang(new Vector2(0.5f, 1), 0, Past, 356, HangHigh + Past);
			RectTransform names = Ui.Area(cabin, "row").Fill(0, Past, 0, 0);
			RectTransform roomBox = Ui.Box(names, "room", Look.Field).rectTransform;
			roomBox.Hang(Middle, 0, 0, 290, Square - 4);
			room = Ui.Label(roomBox, "", 16, Ui.Text, TextAlignmentOptions.Center);
			room.rectTransform.Fill(8, 0, 8, 0);
			Press before = Ui.Icon(names, "<", () => session.NextRoom(-1), "gen_btn_left_normal", "gen_btn_left_over", "gen_btn_left_active", "gen_btn_left_disabled");
			Place(before, names, Middle, -145 - 14, Square - 4, "Previous cabin");
			Press after = Ui.Icon(names, ">", () => session.NextRoom(1), "gen_btn_right_normal", "gen_btn_right_over", "gen_btn_right_active", "gen_btn_right_disabled");
			Place(after, names, Middle, 145 + 14, Square - 4, "Next cabin");

			// ---- what's in hand ----
			card = Ui.Box(root.transform, "card", Look.Window).rectTransform;
			card.Hang(new Vector2(1, 0.5f), -10, 0, 236, 330);
			cardTitle = Ui.Label(card, "", 18, Ui.Accent);
			cardTitle.rectTransform.Hang(new Vector2(0, 1), 12, -8, 212, 26);
			cardInfo = Ui.Label(card, "", 14, Ui.Dim);
			cardInfo.rectTransform.Hang(new Vector2(0, 1), 12, -34, 212, 40);
			cardInfo.alignment = TextAlignmentOptions.TopLeft;
			float row = -80;
			Pair("Turn left", () => session.Turn(-1), "Turn right", () => session.Turn(1), ref row);
			Pair("Tip over", () => session.Tip(false), "Tip sideways", () => session.Tip(true), ref row);
			Pair("Lower", () => session.Lift(-1), "Raise", () => session.Lift(1), ref row);
			float sizes = row;
			usualRows.Add(Pair("Smaller", () => session.Resize(-1), "Bigger", () => session.Resize(1), ref row));
			row = sizes;
			shapeRows.Add(Pair("Narrower", () => session.Stretch(-1, 0), "Wider", () => session.Stretch(1, 0), ref row));
			shapeRows.Add(Pair("Shorter", () => session.Stretch(0, -1), "Longer", () => session.Stretch(0, 1), ref row));
			shapeRows.Add(Pair("Fit to room", session.FitToRoom, "Next look", session.NextLook, ref row));
			lastRow = Pair("Copy", session.CopyChosen, "Remove", session.RemoveChosen, ref row);
			deviceInfo = Ui.Label(card, "", 14, Ui.Text, TextAlignmentOptions.TopLeft);
			deviceInfo.enableWordWrapping = true;
			deviceInfo.lineSpacing = 6;
			SetShape(false, true);
			card.gameObject.SetActive(false);

			// ---- for trying things out ----
			if (session.CanCheat)
			{
				RectTransform testBox = Ui.Box(root.transform, "testing", Look.Window).rectTransform;
				testBox.Hang(Vector2.one, -10, -waysAt, 262, 40);
				waysAt += 46;
				instant = TestButton(testBox, "Instabuild", 6, session.ToggleInstant, "For testing: everything is free and finished at once");
				bankroll = TestButton(testBox, "Bankroll", 133, session.ToggleBankroll, "For testing: materials are free, building still takes time");
			}

			// ---- doorways ----
			waysBox = Ui.Box(root.transform, "doorways", Look.Window).rectTransform;
			waysBox.Hang(Vector2.one, -10, -waysAt, 262, 100);
			waysTitle = Ui.Label(waysBox, "DOORWAYS", 15, Ui.Accent);
			waysTitle.rectTransform.Hang(new Vector2(0, 1), 12, -8, 240, 24);
			waysBox.gameObject.SetActive(false);

			// ---- starting over ----
			resetBox = Ui.Box(root.transform, "reset", Look.Window).rectTransform;
			resetBox.Hang(new Vector2(1, 0), -10, 56, 262, 46);
			resetCabin = ResetButton("Reset cabin", 8, false, "Put this cabin back to how it came");
			resetShip = ResetButton("Reset ship", 134, true, "Put every cabin on this ship back to how it came");

			// ---- words ----
			bottom = Ui.Box(root.transform, "hint", Look.Window).rectTransform;
			bottom.Hang(new Vector2(0.5f, 0), Width / 2, 10, 1180, 38);
			hint = Ui.Label(bottom, "", 16, Ui.Text, TextAlignmentOptions.Center);
			hint.rectTransform.Fill(12, 0, 12, 0);
			hint.enableAutoSizing = true; // smaller letters when the bar is
			hint.fontSizeMin = 10;
			hint.fontSizeMax = 16;
			RectTransform seatBox = Ui.Box(root.transform, "seats", Look.Window).rectTransform;
			seatBox.Hang(Vector2.one, -10, -HangHigh - 4, 262, 38);
			seats = Ui.Label(seatBox, "", 16, Ui.Text, TextAlignmentOptions.Center);
			seats.rectTransform.Fill(8, 0, 8, 0);
			toast = Ui.Label(root.transform, "", 22, Ui.Accent, TextAlignmentOptions.Center);
			toast.rectTransform.Hang(new Vector2(0.5f, 0), Width / 2, 60, 1000, 36);
			toast.gameObject.SetActive(false);

			bubble = Ui.Box(root.transform, "bubble", Look.Window).rectTransform;
			bubble.GetComponent<Image>().raycastTarget = false;
			bubbleText = Ui.Label(bubble, "", 15, Ui.Text, TextAlignmentOptions.Center);
			bubbleText.rectTransform.Fill(8, 0, 8, 0);
			bubble.gameObject.SetActive(false);
			Choose(category);
		}

		Press TestButton(RectTransform box, string text, float x, System.Action action, string tip)
		{
			Press button = Ui.Button(box, text, 14, action);
			((RectTransform)button.transform).Hang(new Vector2(0, 0.5f), x, 0, 123, 28);
			button.Tip = tip;
			button.Enter = () => ShowTip(button);
			button.Exit = HideTip;
			return button;
		}

		const float Square = 32, Round = 48, Past = 8; // how big the icons are, in the bar and below the list
		static readonly Vector2 Middle = new Vector2(0.5f, 0.5f);

		// Where a button goes, how big it looks, and its name for when the mouse is on it
		Press Place(Press button, RectTransform parent, Vector2 corner, float x, float size, string tip)
		{
			((RectTransform)button.transform).Hang(corner, x, 0, size, size);
			if (button.Faces != null) Seen.Fit(button.Back, button.Faces[0], size, size);
			if (button.LampOnSize == 0) button.LampOnSize = button.LampOffSize = size * 0.54f;
			button.Paint();
			button.Tip = tip;
			button.Enter = () => ShowTip(button);
			button.Exit = HideTip;
			return button;
		}

		readonly Press done, help;
		static bool isHelping; // the controls stay out of the way until asked for
		readonly RectTransform cabin, bottom, tools;

		// In the middle of the screen, or as close to it as there's room next to the parts list on a narrow one
		void Center()
		{
			float half = ((RectTransform)root.transform).rect.width / 2;
			bottom.sizeDelta = new Vector2(Mathf.Min(1180, half * 2 - Width - 16), 38);
			float words = Mathf.Max(0, Width + 8 + bottom.sizeDelta.x / 2 - half);
			cabin.anchoredPosition = new Vector2(Mathf.Max(0, Width + 214 + cabin.sizeDelta.x / 2 - half), Past);
			bottom.anchoredPosition = new Vector2(words, 10);
			toast.rectTransform.anchoredPosition = new Vector2(words, isHelping ? 60 : 24);
			if (bottom.gameObject.activeSelf != isHelping) bottom.gameObject.SetActive(isHelping);
			if (help.IsLit != isHelping || help.Ink == null)
			{
				help.Ink = isHelping ? new Color(0.76f, 1, 0, 1) : new Color(0.62f, 0.66f, 0.60f, 1);
				help.IsLit = isHelping;
				help.Paint();
			}
		}

		readonly TextMeshProUGUI sort;
		readonly TextMeshProUGUI waysTitle;
		Room waysOf;
		int firstWay;
		readonly RectTransform resetBox;
		readonly Press resetCabin, resetShip;
		Press asked; // clicked once, waiting for the second click
		float askedUntil;

		Press ResetButton(string text, float x, bool wholeShip, string tip)
		{
			Press button = null;
			button = Ui.Button(resetBox, text, 15, () =>
			{
				if (asked == button) { asked = null; session.Reset(wholeShip); return; }
				if (!session.HasChanges(wholeShip)) { Say(wholeShip ? "Nothing on this ship was changed" : "Nothing in this cabin was changed"); return; }
				asked = button;
				askedUntil = Time.unscaledTime + 4;
				Say(wholeShip ? "This undoes everything you built in every cabin. Click again to do it." : "This undoes everything you built in this cabin. Click again to do it.");
			});
			((RectTransform)button.transform).Hang(new Vector2(0, 0.5f), x, 0, 120, 32);
			button.Tip = tip;
			button.Enter = () => ShowTip(button);
			button.Exit = HideTip;
			return button;
		}

		void ShowReset()
		{
			if (asked != null && Time.unscaledTime > askedUntil) asked = null;
			foreach (Press button in new[] { resetCabin, resetShip })
			{
				bool isAsked = asked == button;
				string text = isAsked ? "Click again" : button == resetCabin ? "Reset cabin" : "Reset ship";
				if (button.Label.text != text) button.Label.text = text;
				if (button.IsLit == isAsked) continue;
				button.Ink = isAsked ? Ui.Warning : (Color?)null;
				button.IsLit = isAsked;
			}
		}

		RectTransform Pair(string one, System.Action first, string two, System.Action second, ref float row)
		{
			RectTransform both = Ui.Area(card, "row").Hang(new Vector2(0, 1), 0, row, 236, 36);
			((RectTransform)Ui.Button(both, one, 15, first).transform).Hang(new Vector2(0, 1), 10, 0, 105, 36);
			Press right = Ui.Button(both, two, 15, second);
			((RectTransform)right.transform).Hang(new Vector2(0, 1), 121, 0, 105, 36);
			if (two == "Remove") { right.Ink = Ui.Warning; right.Paint(); }
			row -= 42;
			return both;
		}

		readonly List<RectTransform> usualRows = new List<RectTransform>(), shapeRows = new List<RectTransform>();
		RectTransform lastRow;
		bool isShape;

		// Floors, walls and ladders have buttons for their size and look
		public void SetShape(bool on, bool force = false)
		{
			if (on == isShape && !force) return;
			isShape = on;
			foreach (RectTransform row in usualRows) row.gameObject.SetActive(!on && device == null);
			foreach (RectTransform row in shapeRows) row.gameObject.SetActive(on);
			float y = usualRows[0].anchoredPosition.y - 42 * (on ? shapeRows.Count : device != null ? 0 : usualRows.Count);
			lastRow.anchoredPosition = new Vector2(0, y);
			FitCard();
		}

		TMP_InputField MakeSearch(RectTransform head)
		{
			Image box = Ui.Box(head, "search", Look.Field);
			box.rectTransform.Hang(new Vector2(0, 1), 8, -8, Width - 16, 34);
			box.gameObject.SetActive(false);
			RectTransform window = Ui.Area(box.transform, "window").Fill(12, 4, 12, 4);
			window.gameObject.AddComponent<RectMask2D>();
			TextMeshProUGUI text = Ui.Label(window, "", 17, Ui.Typed), empty = Ui.Label(window, "Search...", 17, Ui.Dim);
			text.rectTransform.Fill();
			empty.rectTransform.Fill();
			text.overflowMode = TextOverflowModes.Overflow;
			TMP_InputField field = box.gameObject.AddComponent<TMP_InputField>();
			field.textViewport = window;
			field.textComponent = text;
			field.placeholder = empty;
			field.targetGraphic = box;
			field.customCaretColor = true;
			field.caretColor = Ui.Typed;
			field.selectionColor = new Color(Ui.Typed.r, Ui.Typed.g, Ui.Typed.b, 0.3f);
			field.restoreOriginalTextOnEscape = false;
			field.onValueChanged.AddListener(value => { searched = value; Filter(); });
			box.gameObject.SetActive(true);
			return field;
		}

		Scrollbar MakeScrollbar()
		{
			Image track = Ui.Piece(left, "bar", "scrollbarVbg", Look.ScrollTrack, Image.Type.Sliced);
			track.rectTransform.anchorMin = new Vector2(1, 0);
			track.rectTransform.anchorMax = Vector2.one;
			track.rectTransform.pivot = new Vector2(1, 0.5f);
			track.rectTransform.offsetMin = new Vector2(-20, FootHigh + 4);
			track.rectTransform.offsetMax = new Vector2(-6, -HeadHigh);
			Image handle = Ui.Piece(track.transform, "handle", "scrollbarVknob", Look.ScrollThumb, Image.Type.Sliced);
			handle.rectTransform.Fill();
			Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
			bar.handleRect = handle.rectTransform;
			bar.targetGraphic = handle;
			bar.direction = Scrollbar.Direction.BottomToTop;
			return bar;
		}

		// ---- which mods to show ----

		void ToggleMods()
		{
			bool open = !modList.gameObject.activeSelf;
			modList.gameObject.SetActive(open);
			if (!open) return;
			foreach (GameObject row in modRows) Object.Destroy(row);
			modRows.Clear();
			AddModRow(null, "All mods", Catalog.Entries.Count);
			foreach (KeyValuePair<string, int> pair in Catalog.Mods()) AddModRow(pair.Key, pair.Key, pair.Value);
			modContent.sizeDelta = new Vector2(0, modRows.Count * 34);
			modContent.anchoredPosition = Vector2.zero;
		}

		void AddModRow(string name, string label, int count)
		{
			Press row = Ui.Button(modContent, label + "  " + Ui.Faint(count.ToString()), 16, () => { mod = name; modList.gameObject.SetActive(false); Filter(); });
			row.Label.alignment = TextAlignmentOptions.Left;
			row.Label.rectTransform.Fill(12, 0, 8, 0);
			RectTransform place = (RectTransform)row.transform;
			place.anchorMin = new Vector2(0, 1);
			place.anchorMax = Vector2.one;
			place.pivot = new Vector2(0, 1);
			place.sizeDelta = new Vector2(0, 30);
			place.anchoredPosition = new Vector2(0, -modRows.Count * 34);
			row.IsLit = mod == name;
			row.Paint();
			modRows.Add(row.gameObject);
		}

		readonly List<GameObject> modRows = new List<GameObject>();
		string mod;

		// ---- the list ----

		void Choose(string name)
		{
			category = name;
			if (searched.Length > 0) search.text = ""; // filters by itself
			else Filter();
		}

		void Filter(bool keepPlace = false)
		{
			modButton.Label.text = "From  " + Ui.Bright(mod ?? "all mods");
			shown.Clear();
			// a search looks through everything
			string where = searched.Trim().Length > 0 ? Catalog.All : category;
			foreach (KeyValuePair<string, Press> pair in categories) pair.Value.IsLit = pair.Key == where;
			if (Catalog.IsReady) foreach (Entry entry in Catalog.Entries) if (Catalog.Matches(entry, where, mod, searched.Trim()) && (!entry.IsDevice || DeviceParts.IsAvailable(entry.Part))) shown.Add(entry);
			if (where == Catalog.Equipment) shown.Sort((a, b) => { int order = DeviceParts.Rank(a).CompareTo(DeviceParts.Rank(b)); return order != 0 ? order : string.Compare(a.Name, b.Name, System.StringComparison.OrdinalIgnoreCase); });
			sort.text = where;
			count.text = !Catalog.IsReady ? "Getting ready..." : shown.Count == 0 ? "nothing found" : shown.Count + (shown.Count == 1 ? " object" : " objects");
			content.sizeDelta = new Vector2(0, (shown.Count + Across - 1) / Across * RowHigh);
			if (!keepPlace) content.anchoredPosition = Vector2.zero;
			icons.ForgetWaiting();
			Refresh();
		}

		// Only the rows in sight exist; they're reused while scrolling
		void Refresh()
		{
			float high = view.rect.height;
			int first = Mathf.Max(0, Mathf.FloorToInt(content.anchoredPosition.y / RowHigh)), rows = Mathf.CeilToInt(high / RowHigh) + 1;
			while (slots.Count < rows * Across) slots.Add(MakeSlot());
			for (int i = 0; i < slots.Count; ++i)
			{
				Slot slot = slots[i];
				int number = first * Across + i;
				bool isUsed = i < rows * Across && number < shown.Count;
				if (slot.Body.activeSelf != isUsed) slot.Body.SetActive(isUsed);
				if (!isUsed) { slot.Entry = null; continue; }
				slot.Place.anchoredPosition = new Vector2(number % Across * (CellSize + Gap), -(number / Across) * RowHigh);
				if (slot.Entry == shown[number]) { if (slot.Entry.Icon == null) icons.Ask(slot.Entry); continue; } // the waiting list may have been cleared since
				slot.Entry = shown[number];
				slot.Press.Label.text = slot.Entry.Name;
				slot.Picture.texture = slot.Entry.Icon;
				slot.Picture.color = slot.Entry.Icon == null ? new Color(1, 1, 1, 0) : Color.white;
				icons.Ask(slot.Entry);
			}
		}

		Slot MakeSlot()
		{
			Slot slot = new Slot();
			Image back = Ui.Piece(content, "slot", "PartItem_Normal", Look.Button);
			slot.Body = back.gameObject;
			slot.Place = back.rectTransform.Hang(new Vector2(0, 1), 0, 0, CellSize, CellHigh);
			slot.Picture = Ui.Area(slot.Place, "picture").gameObject.AddComponent<RawImage>();
			slot.Picture.rectTransform.Hang(new Vector2(0.5f, 1), 0, -3, CellSize - 6, CellSize - 6);
			slot.Picture.raycastTarget = false;
			slot.Press = slot.Body.AddComponent<Press>();
			slot.Press.Back = back;
			if (Hangar.Tool("PartItem_Normal") != null) slot.Press.Faces = new[] { Hangar.Tool("PartItem_Normal"), Hangar.Tool("PartItem_Over") ?? Hangar.Tool("PartItem_Normal"), Hangar.Tool("PartItem_Normal"), Hangar.Tool("PartItem_Normal") };
			slot.Press.HasSeparateOver = Hangar.Tool("PartItem_Over") != null;
			slot.Press.Label = Ui.Label(slot.Place, "", 12, Ui.Text, TextAlignmentOptions.Center);
			slot.Press.Paint();
			slot.Press.Label.rectTransform.Hang(new Vector2(0.5f, 0), 0, 3, CellSize - 6, 20);
			slot.Press.Click = () => { if (slot.Entry != null && !session.IsHolding) session.Take(slot.Entry); };
			slot.Press.Enter = () => { over = slot; ShowTip(slot.Press); };
			slot.Press.Exit = () => { if (over == slot) { over = null; HideTip(); } };
			return slot;
		}

		// ---- every frame ----

		public bool IsTyping { get { return search.isFocused; } }

		public bool Contains(Vector2 mouse)
		{
			return Has(left, mouse) || Has(top, mouse) || Has(tools, mouse) || Has(cabin, mouse) || Has((RectTransform)done.transform, mouse) || (card.gameObject.activeSelf && Has(card, mouse)) || (waysBox.gameObject.activeSelf && Has(waysBox, mouse)) || Has(resetBox, mouse);
		}

		public bool IsOverList(Vector2 mouse) { return Has(left, mouse); }

		static bool Has(RectTransform area, Vector2 mouse) { return RectTransformUtility.RectangleContainsScreenPoint(area, mouse, null); }

		public void Update()
		{
			if (Catalog.IsReady != wasReady || Catalog.Version != version) { bool isMore = wasReady; wasReady = Catalog.IsReady; version = Catalog.Version; Filter(isMore); }
			if (!wasReady) count.text = Catalog.Progress > 0 ? "Getting ready " + (Catalog.Progress * 100).ToString("0") + "%" : "Getting ready...";
			icons.Work(3);
			foreach (Slot slot in slots)
			{
				if (slot.Entry == null || slot.Picture.texture == slot.Entry.Icon || slot.Entry.Icon == null) continue;
				slot.Picture.texture = slot.Entry.Icon;
				slot.Picture.color = Color.white;
			}

			place.IsLit = session.Tool == Tools.Place;
			move.IsLit = session.Tool == Tools.Move;
			turn.IsLit = session.Tool == Tools.Turn;
			snap.IsLit = session.Snap;
			mirror.IsLit = session.Mirror;
			lamp.IsLit = session.HasLamp;
			gravity.IsLit = session.HasGravity;
			if (instant != null) { instant.IsLit = Cheats.IsInstant; bankroll.IsLit = Cheats.IsPaidFor; }
			undo.IsOff = !session.CanUndo;
			redo.IsOff = !session.CanRedo;
			if (shield.gameObject.activeSelf != session.IsHolding) shield.gameObject.SetActive(session.IsHolding);
			if (toast.gameObject.activeSelf && Time.unscaledTime > toastUntil) toast.gameObject.SetActive(false);
			if (bubble.gameObject.activeSelf) FollowMouse();
			ShowReset();
			Center();
		}

		public void SetHint(string text) { if (hint.text != text) hint.text = text; }

		public void SetRoom(string name) { if (room.text != name) room.text = name; }

		public void SetSeats(string text) { if (seats.text != text) seats.text = text; }

		// ---- doorways ----

		class WayRow
		{
			public GameObject Body;
			public TextMeshProUGUI Name;
			public Press[] Buttons = new Press[3], Sides = new Press[2];
			public Way Way;
			public Room Room;
			public Room.HatchInfo Exit;
		}

		static readonly string[] wayLabels = { "Door", "No door", "No wall" }, sideLabels = { "Opens in", "Opens out" }, sideTips = { "The door swings into this cabin", "The door swings into the cabin next door" };
		static readonly string[] exitLabels = { "Exit", "No exit" }, exitTips = { "This way outside stays", "Take the hatch out and close the wall" };
		const string blockedTip = "This part is in the way. Finish here, right-click it in the hangar and set FreeIva to Passable. It holds less fuel then.";
		static readonly string[] wayTips = { "The wall and the door stay", "Take the door out, keep the wall", "Take the whole wall out, so it's one big room" };

		public void SetWays(Room here, List<Way> ways, List<Room.HatchInfo> exits)
		{
			// more than fit on the screen: the wheel goes through them
			int total = ways.Count + exits.Count, fit = Mathf.Max(2, Mathf.FloorToInt((((RectTransform)root.transform).rect.height - waysAt - 40 - 114) / 72));
			if (here != waysOf) { waysOf = here; firstWay = 0; }
			if (waysBox.gameObject.activeSelf && total > fit && Has(waysBox, Input.mousePosition) && Input.mouseScrollDelta.y != 0) firstWay -= (int)Mathf.Sign(Input.mouseScrollDelta.y);
			firstWay = Mathf.Clamp(firstWay, 0, Mathf.Max(0, total - fit));
			string title = "DOORWAYS" + (total > fit ? "  " + Ui.Faint((firstWay + 1) + "-" + (firstWay + fit) + " of " + total + ", scroll") : "");
			if (waysTitle.text != title) waysTitle.text = title;
			if (total > fit)
			{
				List<Way> someWays = new List<Way>();
				List<Room.HatchInfo> someExits = new List<Room.HatchInfo>();
				for (int i = firstWay; i < firstWay + fit; ++i) if (i < ways.Count) someWays.Add(ways[i]); else someExits.Add(exits[i - ways.Count]);
				ways = someWays;
				exits = someExits;
			}
			int count = ways.Count + exits.Count;
			// the box for what's in hand goes below this one, or takes its place if they don't both fit
			float high = ((RectTransform)root.transform).rect.height, below = waysAt + 40 + count * 64 + 8 + 34 * ways.FindAll(way => way.State == Way.Closed).Count, own = card.sizeDelta.y;
			bool isShown = count > 0 && !(card.gameObject.activeSelf && below + own > high - 110);
			float top = isShown ? below : waysAt;
			card.anchoredPosition = new Vector2(-10, Mathf.Min(0, high / 2 - top - own / 2));
			if (waysBox.gameObject.activeSelf != isShown) waysBox.gameObject.SetActive(isShown);
			if (!isShown) return;
			while (wayRows.Count < count) wayRows.Add(MakeWayRow(wayRows.Count));
			float down = 36;
			for (int i = 0; i < wayRows.Count; ++i)
			{
				WayRow row = wayRows[i];
				bool isUsed = i < count;
				if (row.Body.activeSelf != isUsed) row.Body.SetActive(isUsed);
				if (!isUsed) continue;
				bool isExit = i >= ways.Count, hasSides = !isExit && ways[i].State == Way.Closed;
				((RectTransform)row.Body.transform).anchoredPosition = new Vector2(0, -down);
				down += hasSides ? 98 : 64;
				for (int s = 0; s < 2; ++s)
				{
					if (row.Sides[s].gameObject.activeSelf != hasSides) row.Sides[s].gameObject.SetActive(hasSides);
					if (hasSides) row.Sides[s].IsLit = ways[i].IsDoorIn(here) == (s == 0);
				}
				row.Room = here;
				row.Exit = isExit ? exits[i - ways.Count] : null;
				row.Way = isExit ? null : ways[i];
				string port = isExit ? session.PortAt(here, row.Exit) : null, blocker = isExit && port == null ? session.BlockerAt(here, row.Exit) : null;
				bool hasThird = !isExit && Settings.WallRemoval;
				if (row.Buttons[2].gameObject.activeSelf != hasThird) row.Buttons[2].gameObject.SetActive(hasThird);
				for (int s = 0; s < 2; ++s)
				{
					string label = isExit && port == null ? blocker != null && s == 0 ? "Hatch" : exitLabels[s] : wayLabels[s];
					if (row.Buttons[s].Label.text != label) row.Buttons[s].Label.text = label;
					row.Buttons[s].Tip = isExit && port == null ? blocker != null && s == 0 ? blockedTip : exitTips[s] : wayTips[s];
				}
				if (isExit)
				{
					string where = blocker != null ? "Blocked  " + Ui.Faint(blocker) : (port ?? "Outside") + "  " + Ui.Faint(Way.SideOf(here, row.Exit.Outward(here)));
					if (row.Name.text != where) row.Name.text = where;
					bool isSealed = port != null ? session.IsPortOpen(here, row.Exit) : here.Sealed.Contains(row.Exit.Key);
					row.Buttons[0].IsLit = !isSealed;
					row.Buttons[1].IsLit = isSealed;
					row.Buttons[0].IsOff = row.Buttons[1].IsOff = !here.IsReady;
					continue;
				}
				string name = ways[i].Other(here).Name + "  " + Ui.Faint(ways[i].SideOf(here));
				if (row.Name.text != name) row.Name.text = name;
				bool isReady = ways[i].A.IsReady && ways[i].B.IsReady;
				for (int s = 0; s < 3; ++s)
				{
					row.Buttons[s].IsLit = ways[i].State == s;
					row.Buttons[s].IsOff = !isReady;
				}
			}
			waysBox.sizeDelta = new Vector2(262, down + 4);
		}

		WayRow MakeWayRow(int number)
		{
			WayRow row = new WayRow();
			RectTransform body = Ui.Area(waysBox, "doorway").Hang(new Vector2(0, 1), 0, -36 - number * 64, 262, 60);
			row.Body = body.gameObject;
			row.Name = Ui.Label(body, "", 15, Ui.Text);
			row.Name.rectTransform.Hang(new Vector2(0, 1), 12, 0, 240, 24);
			for (int s = 0; s < 3; ++s)
			{
				int state = s;
				Press button = Ui.Button(body, wayLabels[s], 14, () => { if (row.Exit != null) session.SetExit(row.Room, row.Exit, state == 1); else session.SetWay(row.Way, state); });
				((RectTransform)button.transform).Hang(new Vector2(0, 1), 10 + s * 82, -25, 79, 30);
				button.Tip = wayTips[s];
				button.Enter = () => ShowTip(button);
				button.Exit = HideTip;
				row.Buttons[s] = button;
			}
			for (int s = 0; s < 2; ++s)
			{
				bool isIn = s == 0;
				Press button = Ui.Button(body, sideLabels[s], 14, () => session.SetDoorIn(row.Way, row.Room, isIn));
				((RectTransform)button.transform).Hang(new Vector2(0, 1), 10 + s * 123, -59, 120, 30);
				button.Tip = sideTips[s];
				button.Enter = () => ShowTip(button);
				button.Exit = HideTip;
				row.Sides[s] = button;
			}
			return row;
		}

		TextMeshProUGUI deviceInfo;
		string device;

		// Things that work come in one size, and have a few more words
		public void SetDevice(string text)
		{
			if (device == text) return;
			bool wasOne = device != null;
			device = text;
			deviceInfo.text = text ?? "";
			if (wasOne != (text != null)) SetShape(isShape, true); else if (text != null) FitCard();
		}

		void FitCard()
		{
			float high = -lastRow.anchoredPosition.y + 48;
			if (device != null)
			{
				float words = deviceInfo.GetPreferredValues(device, 212, 0).y;
				deviceInfo.rectTransform.Hang(new Vector2(0, 1), 12, -high - 2, 212, words + 4);
				high += words + 14;
			}
			card.sizeDelta = new Vector2(236, high);
		}

		public void SetCard(string title, string info)
		{
			bool isShown = title != null;
			if (card.gameObject.activeSelf != isShown) card.gameObject.SetActive(isShown);
			if (!isShown) return;
			if (cardTitle.text != title) cardTitle.text = title;
			if (cardInfo.text != info) cardInfo.text = info;
		}

		public void Say(string text)
		{
			toast.text = text;
			toast.gameObject.SetActive(true);
			toastUntil = Time.unscaledTime + 3;
		}

		void ShowTip(Press press)
		{
			if (session.IsHolding) return;
			string text = over != null && over.Press == press && over.Entry != null ? over.Entry.Name + "  " + (over.Entry.IsDevice ? session.Price(over.Entry) + "  " : "") + Ui.Faint((over.Entry.From != "" ? over.Entry.From + ", " : "") + over.Entry.Mod) : press.Tip;
			if (string.IsNullOrEmpty(text)) return;
			ShowBubble(text);
			isButtonNamed = true;
		}

		bool isButtonNamed;

		// Takes away the name of something in the cabin. The mouse can be on a button by now, that name stays.
		public void HideName()
		{
			if (!isButtonNamed) HideTip();
		}

		public void ShowBubble(string text)
		{
			isButtonNamed = false;
			if (bubbleText.text != text || !bubble.gameObject.activeSelf)
			{
				bubbleText.text = text;
				bubble.gameObject.SetActive(true);
				bubble.sizeDelta = new Vector2(bubbleText.GetPreferredValues(text).x + 24, 30);
			}
			FollowMouse();
		}

		public void HideTip() { isButtonNamed = false; if (bubble.gameObject.activeSelf) bubble.gameObject.SetActive(false); }

		void FollowMouse()
		{
			Vector2 at;
			RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)root.transform, Input.mousePosition, null, out at);
			Rect screen = ((RectTransform)root.transform).rect;
			bubble.anchorMin = bubble.anchorMax = bubble.pivot = new Vector2(0.5f, 0.5f);
			Vector2 half = bubble.sizeDelta / 2;
			// above the mouse at the bottom of the screen, clear of the round buttons there
			at += at.y < screen.yMin + FootHigh + 10 ? new Vector2(half.x - 8, half.y + 34) : new Vector2(half.x + 16, -half.y - 14);
			at.x = Mathf.Min(at.x, screen.xMax - half.x - 4);
			at.y = Mathf.Max(at.y, screen.yMin + half.y + 4);
			bubble.anchoredPosition = at;
		}

		public void Destroy() { Object.Destroy(root); }
	}
}
