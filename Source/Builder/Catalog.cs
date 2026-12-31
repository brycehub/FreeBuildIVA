using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// One thing in the parts list
	public class Entry
	{
		public string Source, Name, Mod = "", Category;
		public string From = ""; // the cabin it's part of
		public string Kind = ""; // what a working thing is for
		public int Order; // when it was added
		public bool IsFixed; // already knows its up and front
		public SitSpot Sit;
		public Bounds Bounds;
		public Vector3 Up = Vector3.up, Front = Vector3.forward; // in the object's own space. Up points away from what it stands on.
		public bool Sticks; // flat things lie against a wall, others stay upright
		public bool GoesBeside; // it sticks, but next to other furniture it stands on the floor, so that you can make a row
		public Texture2D Icon;
		public Vector3 Outside; // where its surfaces point on average: a poster has one side, a box has none
		public Quaternion Tip = Quaternion.identity; // how the player last tipped it

		public bool IsSeat { get { return Sit != null; } }
		public bool IsDevice { get { return Device.Is(Source); } }
		public AvailablePart Part { get { return PartLoader.getPartInfoByName(Source.Substring(Source.IndexOf(':') + 1)); } }

		// Turns the object so that up is up and front is forward
		public Quaternion Upright { get { return Tip * Quaternion.Inverse(Quaternion.LookRotation(Front, Up)); } }

		readonly Dictionary<Vector3, int> ups = new Dictionary<Vector3, int>();
		Vector3 facing;
		readonly List<SitSpot> sits = new List<SitSpot>();

		// Learn from how the game's own cabins use it
		public void SeenAt(Item item, Vector3 roomUp, Vector3 roomCenter)
		{
			Quaternion back = Quaternion.Inverse(item.Home.Rotation);
			Vector3 up = Room.NearestAxis(back * roomUp);
			int count;
			ups.TryGetValue(up, out count);
			ups[up] = count + 1;
			facing += back * (roomCenter - item.Home.Position).normalized;
		}

		// A table next to a chair isn't a seat, even if a kerbal sits right up against it
		bool IsSatOn
		{
			get
			{
				if (Category == Catalog.Seats || Category == "" || Source.IndexOf("Bike", StringComparison.OrdinalIgnoreCase) >= 0) return true;
				int uses = 0;
				foreach (int count in ups.Values) uses += count;
				Vector3 size = Bounds.size;
				return Category == Catalog.Decor && uses >= 3 && sits.Count > uses * 0.9f && Mathf.Min(size.x, Mathf.Min(size.y, size.z)) > 0.2f;
			}
		}

		public void SatAt(SitSpot sit) { sits.Add(sit); }

		public void Decide()
		{
			if (IsFixed) return;
			IsFixed = true;
			if (Sit == null && sits.Count > 0 && IsSatOn)
			{
				int best = -1;
				foreach (SitSpot sit in sits)
				{
					int agree = 0;
					foreach (SitSpot other in sits) if (Vector3.Distance(sit.Position, other.Position) < 0.04f && Quaternion.Angle(sit.Rotation, other.Rotation) < 8) ++agree;
					if (agree > best) { best = agree; Sit = sit; }
				}
			}

			Vector3 size = Bounds.size;
			float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z)), thinnest = Mathf.Min(size.x, Mathf.Min(size.y, size.z)), middle = size.x + size.y + size.z - longest - thinnest;
			if (Sit != null)
			{
				Up = Room.NearestAxis(Sit.Rotation * Vector3.up);
				Front = Across(Sit.Rotation * Vector3.forward, Up);
				if (Category == Catalog.Decor) Category = Catalog.Seats;
				return;
			}

			int most = 0;
			foreach (KeyValuePair<Vector3, int> pair in ups) if (pair.Value > most) { most = pair.Value; Up = pair.Key; }
			bool isBar = middle < longest * 0.25f;
			Sticks = thinnest < middle * 0.36f || longest < 0.13f || (isBar && Category != Catalog.Storage) || Category == Catalog.Lights;
			if (!Sticks)
			{
				Vector3 open = Outside - Up * Vector3.Dot(Outside, Up); // furniture without a back shows its front
				Front = Across(open.magnitude > 0.2f ? open : facing, Up);
				return;
			}

			// a flat thing: its thin side faces the wall, with the origin on the wall side
			Vector3 thin = thinnest == size.x ? Vector3.right : thinnest == size.y ? Vector3.up : Vector3.forward;
			if (longest < 0.13f && ups.Count == 0 && Mathf.Abs(Bounds.center.y) > 0.002f) thin = Vector3.up;
			else if (thinnest > middle * 0.36f)
			{
				// about as thick as it is wide: the side its origin sits on is the one that touches the wall
				float furthest = 0.3f;
				for (int i = 0; i < 3; ++i)
				{
					if (size[i] == longest) continue;
					float off = Mathf.Abs(Bounds.center[i]) / size[i];
					if (off <= furthest) continue;
					furthest = off;
					thin = Vector3.zero;
					thin[i] = 1;
				}
			}
			float side = Vector3.Dot(Outside, thin);
			if (Mathf.Abs(side) < 0.25f) side = Mathf.Abs(Vector3.Dot(Bounds.center, thin)) < thinnest * 0.2f ? Vector3.Dot(facing, thin) : Vector3.Dot(Bounds.center, thin);
			Vector3 top = Up;
			Up = side < 0 ? -thin : thin;
			Front = Across(top, Up);
		}

		// The axis nearest to a direction, square to "up"
		static Vector3 Across(Vector3 direction, Vector3 up)
		{
			direction -= up * Vector3.Dot(direction, up);
			if (direction.sqrMagnitude < 1e-4f) direction = Mathf.Abs(up.z) < 0.5f ? Vector3.forward : Vector3.up;
			return Room.NearestAxis(direction - up * Vector3.Dot(direction, up));
		}
	}

	// Everything that can be placed, gathered from the installed mods
	public static class Catalog
	{
		public const string Seats = "Seats", Living = "Living", Storage = "Storage", Science = "Science", Screens = "Screens", Lights = "Lights", Fittings = "Fittings", Decor = "Decor", Controls = "Controls", BuiltIn = "Built-in", ShipParts = "Ship parts", Equipment = "Equipment", Building = "Structure", Flags = "Flags", All = "Everything";
		public static readonly string[] Categories = { Seats, Building, Equipment, Living, Storage, Science, Screens, Lights, Fittings, Decor, Flags, Controls, BuiltIn, ShipParts, All };

		public static readonly List<Entry> Entries = new List<Entry>();
		public static bool IsReady;
		public static float Progress;
		public static int Version; // goes up whenever things were added
		public static bool IsComplete;

		static readonly Dictionary<string, Entry> bySource = new Dictionary<string, Entry>();
		static bool isBusy;

		public static Entry Find(string source)
		{
			Entry entry;
			return bySource.TryGetValue(source, out entry) ? entry : null;
		}

		// For something made to measure
		public static Entry For(string source)
		{
			Entry entry = Find(source);
			if (entry == null) bySource[source] = entry = Structure.EntryFor(source);
			return entry;
		}

		// Something picked up in a cabin may not be in the list, but still needs an up and a front
		public static Entry For(Item item)
		{
			Entry entry = Find(item.Source);
			if (entry != null) return entry;
			if (Structure.Is(item.Source)) return For(item.Source);
			entry = new Entry { Source = item.Source, Name = item.Label, Bounds = item.Source.StartsWith("prop:", StringComparison.Ordinal) ? item.Bounds : CopyBounds(item), Sit = item.Sit, Category = "" };
			if (item.Seats.Count > 0 && item.Seats[0].Point != null && entry.Sit == null) entry.Sit = SitOf(item, item.Seats[0]);
			entry.SeenAt(item, item.Room.UpAt(item.Home.Position), item.Room.CenterAt(item.Home.Position));
			entry.Decide();
			bySource[item.Source] = entry;
			return entry;
		}

		// Seconds of work per frame: hurry while the player is waiting for it, stay out of the way otherwise
		static float Budget { get { return Session.Current != null ? 0.022f : 0.004f; } }

		public static IEnumerator Build()
		{
			if (IsComplete || isBusy) yield break;
			isBusy = true;
			float frame = Time.realtimeSinceStartup;
			Dictionary<string, string> mods = ModsOfProps();
			foreach (Entry entry in Structure.Entries()) Add(entry);
			foreach (Entry entry in DeviceParts.Entries) Add(entry);

			foreach (InternalProp prop in PartLoader.Instance.internalProps)
			{
				if (prop == null || string.IsNullOrEmpty(prop.propName) || IsUnwanted(prop)) continue;
				Bounds bounds;
				if (!Item.Measure(prop.transform, new[] { prop.transform }, out bounds)) continue;
				float longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
				if (longest < 0.004f || longest > 6 || bySource.ContainsKey("prop:" + prop.propName)) continue;
				string mod;
				Entry entry = new Entry { Source = "prop:" + prop.propName, Name = Names.Pretty(prop.propName), Bounds = bounds, Mod = mods.TryGetValue(prop.propName, out mod) ? mod : "" };
				entry.Category = CategoryOf(prop.propName, entry.Mod);
				entry.Outside = OutsideOf(prop.transform);
				InternalSeat seat = prop.GetComponent<InternalSeat>();
				Transform point = seat == null ? null : Room.PointOf(seat, prop.transform);
				if (point != null) entry.Sit = SitOf(prop.transform, 1, point, seat);
				Add(entry);
				if (Time.realtimeSinceStartup - frame > Budget) { yield return null; frame = Time.realtimeSinceStartup; }
			}

			List<InternalModel> cabins = PartLoader.Instance.internalParts;
			Dictionary<string, string> titles = TitlesOfCabins();
			HashSet<string> looks = new HashSet<string>();
			for (int i = 0; i < cabins.Count; ++i)
			{
				Progress = i / (float)cabins.Count;
				if (cabins[i] != null)
				{
					try { Study(cabins[i], titles, looks); }
					catch (Exception error) { Debug.LogWarning("[FreeBuildIVA] skipped " + cabins[i].internalName + " for the parts list: " + error.Message); }
				}
				if (Time.realtimeSinceStartup - frame > Budget) { yield return null; frame = Time.realtimeSinceStartup; }
			}

			Settle();
			Progress = 1;
			IsReady = true;
			int seats = 0;
			foreach (Entry entry in Entries) if (entry.IsSeat) ++seats;
			Debug.Log("[FreeBuildIVA] parts list ready: " + Entries.Count + " objects, " + seats + " of them seats");

			// the rest can trickle in while the player already builds
			foreach (InternalModel cabin in cabins)
			{
				if (cabin == null || !titles.ContainsKey(cabin.internalName)) continue;
				IEnumerator work = StudyFurniture(cabin, titles[cabin.internalName], looks);
				while (true)
				{
					bool more;
					try { more = work.MoveNext(); }
					catch (Exception error) { Debug.LogWarning("[FreeBuildIVA] skipped the furniture of " + cabin.internalName + ": " + error.Message); break; }
					if (!more) break;
					yield return null;
				}
				if (Time.realtimeSinceStartup - frame > Budget) { yield return null; frame = Time.realtimeSinceStartup; }
			}
			Settle();
			foreach (AvailablePart part in new List<AvailablePart>(PartLoader.LoadedPartsList))
			{
				Entry entry = null;
				try { entry = ShipPartEntry(part); }
				catch (Exception error) { Debug.LogWarning("[FreeBuildIVA] skipped " + part.name + ": " + error.Message); }
				if (entry != null) Add(entry);
				if (Time.realtimeSinceStartup - frame > Budget) { yield return null; frame = Time.realtimeSinceStartup; }
			}
			Settle();
			IsComplete = true;
			isBusy = false;
			Debug.Log("[FreeBuildIVA] parts list complete: " + Entries.Count + " objects from " + Mods().Count + " mods");
		}

		static Entry ShipPartEntry(AvailablePart part) { return bySource.ContainsKey("part:" + part.name) ? null : Builder.ShipParts.EntryFor(part); }

		static void Settle()
		{
			foreach (Entry entry in Entries) entry.Decide();
			Entries.Sort((a, b) =>
			{
				if (Structure.Is(a.Source) || Structure.Is(b.Source))
				{
					// these stay in the order they were made: first floors, then walls, then ladders, and the ship's own flag before the others
					if (!Structure.Is(a.Source) || !Structure.Is(b.Source)) return Structure.Is(a.Source) ? -1 : 1;
					return a.Order.CompareTo(b.Order);
				}
				int order = string.Compare(Rank(a.Mod), Rank(b.Mod), StringComparison.OrdinalIgnoreCase);
				if (order == 0) order = string.Compare(a.From, b.From, StringComparison.OrdinalIgnoreCase);
				return order != 0 ? order : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
			});
			++Version;
		}

		// Every mod that has something in the list, and how much
		public static List<KeyValuePair<string, int>> Mods()
		{
			Dictionary<string, int> counts = new Dictionary<string, int>();
			foreach (Entry entry in Entries)
			{
				int count;
				counts.TryGetValue(entry.Mod, out count);
				counts[entry.Mod] = count + 1;
			}
			List<KeyValuePair<string, int>> mods = new List<KeyValuePair<string, int>>(counts);
			mods.Sort((a, b) => string.Compare(Rank(a.Key), Rank(b.Key), StringComparison.OrdinalIgnoreCase));
			return mods;
		}

		// Everything that's part of a cabin's own model: beds, desks, lockers, consoles
		static IEnumerator StudyFurniture(InternalModel cabin, string title, HashSet<string> looks)
		{
			Room room = Room.Study(cabin);
			string mod;
			if (!modsOfCabins.TryGetValue(cabin.internalName, out mod)) mod = "";
			foreach (Item item in room.Items)
			{
				if (item.Source.StartsWith("prop:", StringComparison.Ordinal) || item.Seats.Count > 0 || Find(item.Source) != null) continue;
				string category = CategoryOf(item.Body.name, mod);
				AddFurniture(room, item, item.Label, category == Decor || category == Controls ? BuiltIn : category, mod, title, looks, 0, Vector3.zero);
			}
			int number = 0;
			foreach (Room.Search search in room.Searches())
			{
				List<Cluster> clusters = null;
				bool isDone = false;
				Room.Search now = search;
				System.Threading.ThreadPool.QueueUserWorkItem(state =>
				{
					try { clusters = now.Work(); }
					catch (Exception) { }
					isDone = true;
				});
				while (!System.Threading.Volatile.Read(ref isDone)) yield return null;
				if (clusters == null) continue;
				foreach (Cluster cluster in clusters)
				{
					Item item = room.PieceItem(search, cluster);
					if (Find(item.Source) != null) continue;
					bool isLadder = cluster.Ladder != null && cluster.Ladder.Rungs > 0;
					if (AddFurniture(room, item, isLadder ? "Ladder" : cluster.Ladder != null ? "Handle " + (number + 1) : "Piece " + (number + 1), isLadder ? CategoryOf("ladder", mod) : BuiltIn, mod, title, looks, cluster.Triangles.Count, Quaternion.Inverse(item.Home.Rotation) * cluster.Outside)) ++number;
				}
			}
		}

		static bool AddFurniture(Room room, Item item, string name, string category, string mod, string title, HashSet<string> looks, int detail, Vector3 outside)
		{
			Bounds bounds = CopyBounds(item);
			Vector3 size = bounds.size;
			float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z)), thinnest = Mathf.Min(size.x, Mathf.Min(size.y, size.z)), middle = size.x + size.y + size.z - longest - thinnest;
			// not worth listing: screws, stickers and whole walls
			if (longest < 0.14f || longest > 1.6f || middle < 0.07f || thinnest < 0.012f || (detail > 0 && detail < 10)) return false;
			if (!looks.Add(LookOf(item) + " " + detail)) return false;
			Entry entry = new Entry { Source = item.Source, Name = name, From = title, Mod = mod, Category = category, Bounds = bounds, Outside = outside };
			entry.SeenAt(item, room.UpAt(item.Home.Position), room.CenterAt(item.Home.Position));
			Add(entry);
			return true;
		}

		// Stock things first
		static string Rank(string mod) { return mod == "Stock" ? " 0" : mod; }

		static Vector3 OutsideOf(Transform body)
		{
			Vector3 sum = Vector3.zero;
			int count = 0;
			foreach (MeshRenderer renderer in body.GetComponentsInChildren<MeshRenderer>(true))
			{
				Mesh mesh = Item.MeshOf(renderer);
				if (mesh == null || !mesh.isReadable || mesh.vertexCount > 4000 || Room.IsMask(renderer)) continue;
				Matrix4x4 matrix = body.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
				foreach (Vector3 normal in mesh.normals) { sum += matrix.MultiplyVector(normal).normalized; ++count; }
			}
			return count == 0 ? Vector3.zero : sum / count;
		}

		static void Add(Entry entry)
		{
			entry.Order = Entries.Count;
			Entries.Add(entry);
			bySource[entry.Source] = entry;
		}

		static void Study(InternalModel cabin, Dictionary<string, string> titles, HashSet<string> looks)
		{
			Room room = Room.Study(cabin);
			string title;
			bool isUsed = titles.TryGetValue(cabin.internalName, out title);
			foreach (Item item in room.Items)
			{
				Entry entry = Find(item.Source);
				if (entry == null)
				{
					// part of the cabin's model: worth listing if it's a seat or cargo
					if (!isUsed || item.Source.StartsWith("prop:", StringComparison.Ordinal)) continue;
					string category = item.Seats.Count > 0 ? Seats : IsCargo(item) ? Storage : null;
					Vector3 size = CopyBounds(item).size;
					if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > 1.15f) continue; // a whole room with a seat in it
					if (category == null || !looks.Add(LookOf(item))) continue;
					string name = item.Seats.Count > 0 ? "Seat" : item.Label;
					entry = new Entry { Source = item.Source, Name = name + ", " + title, From = title, Mod = modsOfCabins.ContainsKey(cabin.internalName) ? modsOfCabins[cabin.internalName] : "", Category = category, Bounds = CopyBounds(item) };
					Add(entry);
				}
				entry.SeenAt(item, room.UpAt(item.Home.Position), room.CenterAt(item.Home.Position));
				foreach (Seat seat in item.Seats) entry.SatAt(SitOf(item, seat));
			}
		}

		// A copy keeps the object's size but loses its scaling, so measure it that way
		static Bounds CopyBounds(Item item) { return Scaled(item.Bounds, item.Body.lossyScale / item.Scale); }

		public static Bounds Scaled(Bounds bounds, Vector3 scale)
		{
			return new Bounds(Vector3.Scale(bounds.center, scale), new Vector3(Mathf.Abs(bounds.size.x * scale.x), Mathf.Abs(bounds.size.y * scale.y), Mathf.Abs(bounds.size.z * scale.z)));
		}

		static bool IsCargo(Item item)
		{
			Vector3 size = CopyBounds(item).size;
			float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
			if (longest < 0.15f || longest > 1.4f) return false;
			string name = item.Body.name.ToLowerInvariant();
			return name.Contains("bag") || name.Contains("cargo") || name.Contains("crate") || name.Contains("locker");
		}

		// Sixteen identical seats should give one entry
		static string LookOf(Item item)
		{
			Vector3 size = CopyBounds(item).size;
			float low = Mathf.Min(size.x, Mathf.Min(size.y, size.z)), high = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
			MeshFilter filter = item.Body.GetComponent<MeshFilter>();
			int detail = filter == null || filter.sharedMesh == null || item.Source.StartsWith("piece:", StringComparison.Ordinal) ? 0 : filter.sharedMesh.vertexCount;
			return detail + " " + low.ToString("0.00") + " " + (size.x + size.y + size.z - low - high).ToString("0.00") + " " + high.ToString("0.00");
		}

		static SitSpot SitOf(Item item, Seat seat)
		{
			bool isProp = item.Source.StartsWith("prop:", StringComparison.Ordinal);
			InternalSeat module = seat.Live;
			if (module == null && item.Room.Model != null)
			{
				int number = seat.StockIndex;
				if (number >= 0 && number < item.Room.Model.seats.Count) module = item.Room.Model.seats[number];
			}
			return SitOf(item.Body, isProp ? item.Body.lossyScale.x : 1, seat.Point, module);
		}

		static SitSpot SitOf(Transform body, float bodyScale, Transform point, InternalSeat seat)
		{
			if (Mathf.Abs(bodyScale) < 1e-3f) bodyScale = 1;
			SitSpot sit = new SitSpot
			{
				Position = Quaternion.Inverse(body.rotation) * (point.position - body.position) / bodyScale,
				Rotation = Quaternion.Inverse(body.rotation) * point.rotation
			};
			if (seat != null)
			{
				sit.KerbalScale = seat.kerbalScale;
				sit.KerbalOffset = seat.kerbalOffset * Mathf.Abs(point.lossyScale.x);
				sit.EyeOffset = seat.kerbalEyeOffset;
				sit.Helmet = seat.allowCrewHelmet;
			}
			return sit;
		}

		static Dictionary<string, string> TitlesOfCabins()
		{
			Dictionary<string, string> titles = new Dictionary<string, string>();
			foreach (AvailablePart part in PartLoader.LoadedPartsList)
			{
				string name = part.internalConfig == null ? null : part.internalConfig.GetValue("name");
				if (name == null || titles.ContainsKey(name)) continue;
				titles.Add(name, part.title);
				modsOfCabins[name] = ModOf(part);
			}
			return titles;
		}

		static readonly Dictionary<string, string> modsOfCabins = new Dictionary<string, string>();

		public static string ModOf(AvailablePart part)
		{
			string url = part.partUrl ?? "";
			int slash = url.IndexOf('/');
			return ModName(slash < 0 ? url : url.Substring(0, slash));
		}

		static Dictionary<string, string> ModsOfProps()
		{
			Dictionary<string, string> mods = new Dictionary<string, string>();
			foreach (UrlDir.UrlConfig config in GameDatabase.Instance.GetConfigs("PROP"))
			{
				string name = config.config.GetValue("name"), url = config.url;
				if (name == null || mods.ContainsKey(name)) continue;
				int slash = url.IndexOf('/');
				mods.Add(name, ModName(slash < 0 ? url : url.Substring(0, slash)));
			}
			return mods;
		}

		public static string ModName(string folder)
		{
			switch (folder)
			{
				case "Squad": case "SquadExpansion": return "Stock";
				case "NearFutureProps": return "Near Future";
				case "HabTechProps": return "HabTech";
				case "MOARdV": return "MOARdV's Avionics";
				case "JSI": return "RasterPropMonitor";
				case "NearFutureSpacecraft": return "Near Future Spacecraft";
				case "NearFutureElectrical": return "Near Future Electrical";
				case "NearFuturePropulsion": return "Near Future Propulsion";
				case "NearFutureConstruction": return "Near Future Construction";
				case "NearFutureLaunchVehicles": return "Near Future Launch Vehicles";
				case "PlanetaryBaseInc": return "Planetary Base";
				case "Benjee10_MMSEV": return "Benjee10 MMSEV";
				case "ExtraplanetaryLaunchpads": return "Extraplanetary Launchpads";
				case "UmbraSpaceIndustries": case "000_USITools": return "Umbra Space";
				case "StationPartsExpansionRedux": return "Station Parts";
				case "WildBlueIndustries": return "Wild Blue";
				case "StationPartsExpansionReduxIVAs": return "Station Parts";
				case "": return "Unknown";
				default: return folder;
			}
		}

		static bool IsUnwanted(InternalProp prop)
		{
			string name = prop.propName;
			if (prop.GetComponent<FreeIva.FreeIvaHatch>() != null) return true;
			foreach (string word in new[] { "Hatch", "HTCH", "Invisible", "Blocked", "Blocker", "HarnessBuckle", "DoorHandle", "_wModule" })
			{
				if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			}
			return false;
		}

		// ---- categories, by name ----

		static bool Has(string name, params string[] words)
		{
			foreach (string word in words) if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			return false;
		}

		public static bool IsLight(string prop) { return CategoryOf(prop, "") == Lights; }

		static string CategoryOf(string name, string mod)
		{
			bool isAvionics = mod == "ASET" || mod == "MOARdV's Avionics" || mod == "RasterPropMonitor";
			bool isSwitch = Has(name, "switch", "tggl", "toggle", "button", "_pb_", "pb_", "knob", "rheo", "swTumbl", "swPush", "swRotary", "indicator", "lever", "label", "lable", "digital", "onLANDING");
			if (Has(name, "seat", "chair", "stool", "bench", "sofa", "couch") && !isSwitch && !Has(name, "workbench")) return Seats;
			if (isSwitch && (isAvionics || !Has(name, "MFD", "screen"))) return Has(name, "LABL", "Lable", "Label") && !isAvionics ? Decor : Controls;
			if (Has(name, "_LGHT_", "omnilight", "spotlight", "tubelight", "lamp", "lightbox", "InternalLight") && !Has(name, "blinking", "signal")) return Lights;
			if (Has(name, "MFD", "_COMP_", "_SCRN_", "monitor", "screen", "laptop", "keyboard", "HUD", "television", "projector", "DigitalPicture", "_CNSL_", "console", "supercomputer", "workstation")) return Screens;
			if (Has(name, "_SCI_", "_PLNT_", "flask", "beaker", "microscope", "science", "sample", "plant", "specimen", "glovebox", "labFlask", "centrifuge", "shard")) return Science;
			if (Has(name, "bag", "cargo", "CRGO", "crate", "locker", "cabinet", "cupboard", "container", "_RACK_", "drawer", "net_")) return Storage;
			if (Has(name, "bed", "bunk", "sleep", "pillow", "hammock", "_GYM_", "table", "_FOOD_", "galley", "food", "coffee", "beverage", "drink", "icecream", "mckerman", "sanitary", "toilet", "shower", "sink", "stove", "kitchen", "workbench")) return Living;
			if (Has(name, "handrail", "_RAIL_", "rail", "ladder", "vent", "fan_", "extinguisher", "socket", "speaker", "divider", "plate", "panel", "radio", "velcro", "shield", "alarm", "alertlight")) return isAvionics && !Has(name, "vent", "rail", "ladder", "extinguisher") ? Controls : Fittings;
			if (Has(name, "_PAPR_", "_LABL_", "poster", "photo", "paper", "postit", "note", "toy", "dalek", "flag", "manual", "camera", "book", "blackboard", "whiteboard", "corkboard", "checklist", "clipboard")) return Decor;
			return isAvionics || mod == "Stock" ? Controls : Decor;
		}

		public static bool Matches(Entry entry, string category, string mod, string search)
		{
			if (mod != null && entry.Mod != mod) return false;
			if (category != All && entry.Category != category) return false;
			if (string.IsNullOrEmpty(search)) return true;
			foreach (string word in search.Split(' '))
			{
				if (word.Length > 0 && !Has(entry.Name, word) && !Has(entry.Source, word) && !Has(entry.Mod, word) && !Has(entry.From, word) && !Has(entry.Category, word) && !Has(entry.Kind, word)) return false;
			}
			return true;
		}
	}
}
