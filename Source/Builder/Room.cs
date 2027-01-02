using System;
using System.Collections.Generic;
using System.Globalization;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Marks things this mod put in a cabin
	public class PlacedTag : MonoBehaviour { }

	// Marks furniture cut out of the cabin's own model
	public class PieceTag : MonoBehaviour { }

	// Lets a cabin's changes be found again from the cabin
	public class RoomTag : MonoBehaviour
	{
		public Room Room;

		void LateUpdate() { if (Room != null) Room.Bumpers.Update(); }
	}

	// Where a kerbal sits on a seat, and how. Saved with every placed seat.
	public class SitSpot
	{
		public Vector3 Position;
		public Quaternion Rotation = Quaternion.identity;
		public Vector3 KerbalScale = Vector3.one, KerbalOffset, EyeOffset;
		public bool Helmet;
	}

	// One cabin, either the real one in flight or a copy shown in the VAB, and everything in it
	public class Room
	{
		const string JoinPrefix = "FreeBuildIVA"; // what WallRemover adds

		public Part Part;
		public InternalModel Model;
		public readonly Bumpers Bumpers;

		Room() { Bumpers = new Bumpers(this); }

		public bool IsLive;
		public Bounds? Annex; // a room of ours below the cabin
		public float MirrorTurn, MirrorShift; // where the mirror line is: degrees from the usual one, and how far from the middle

		// Which of the two a point is in
		public Bounds? Walkway; // the cabin with everything under its dome
		public Bounds PartOf(Vector3 at)
		{
			Bounds own = Walkway ?? Bounds;
			return Annex.HasValue && Annex.Value.SqrDistance(at) < own.SqrDistance(at) ? Annex.Value : own;
		}
		public bool IsBelow(Vector3 world) { return Annex.HasValue && Annex.Value.Contains(Root.InverseTransformPoint(world)); }
		public float DistanceTo(Vector3 at)
		{
			float distance = Mathf.Sqrt(PartOf(at).SqrDistance(at));
			return IsRing ? Mathf.Max(distance, hub - Flat(at)) : distance; // the middle isn't part of the ring
		}

		public List<Item> Items = new List<Item>();
		public Bounds Bounds; // in the cabin's space
		public Vector3 Up = Vector3.up, Front = Vector3.back; // which way kerbals sit and face, in the cabin's space
		public bool IsUpGuessed; // nobody sits in here
		public readonly List<HatchInfo> Hatches = new List<HatchInfo>();
		public Dictionary<string, int> Ways = new Dictionary<string, int>(); // what the player decided for each hatch
		public Dictionary<string, bool> Doors = new Dictionary<string, bool>(); // whether the door of a doorway is on this side
		public bool IsReady; // everything in it can be pointed at
		public HashSet<string> Sealed = new HashSet<string>();
		public readonly List<Hole> Cuts = new List<Hole>(); // holes that are always there, like an elevator's

		bool isLoading;
		readonly List<Seat> stockSeats = new List<Seat>();
		readonly List<Item> belts = new List<Item>();
		readonly List<Shell> shells = new List<Shell>();
		List<Change> missing = new List<Change>(); // saved changes to things that aren't here right now
		public List<Change> Missing { get { return missing; } set { missing = value; } }

		// What everything in here is measured from and hangs on. In a ring that's the thing that spins.
		public Transform Root { get { return spinner == null ? Model.transform : spinner; } }
		Transform spinner;

		// ---- centrifuges ----

		public bool IsRing, IsCore;
		public float RingMiddle; // halfway between the ring's side walls
		float ringHeight; // how far from the axle people sit

		// Which way something has to be turned so that the ring's lowest point ends up here. Everywhere else up is always up.
		public Quaternion TurnTo(Vector3 at)
		{
			if (!IsRing || at.x * at.x + at.y * at.y < 1e-4f) return Quaternion.identity;
			return Quaternion.AngleAxis(Mathf.Atan2(-Up.x * at.y + Up.y * at.x, -Up.x * at.x - Up.y * at.y) * Mathf.Rad2Deg, Vector3.forward);
		}

		public Vector3 UpAt(Vector3 at) { return TurnTo(at) * Up; }
		public Vector3 FrontAt(Vector3 at) { return TurnTo(at) * Front; }

		// The middle of the cabin, as seen from this place
		public Vector3 CenterAt(Vector3 at) { return IsRing ? TurnTo(at) * (-Up * (ringHeight - 0.3f)) + new Vector3(0, 0, RingMiddle) : Bounds.center; }

		// While something is being put down, everything is worked out as if that place were the lowest point of the ring
		public Quaternion Level = Quaternion.identity;
		public Vector3 ToWorld(Vector3 at) { return Root.TransformPoint(Level * at); }
		public Vector3 WayToWorld(Vector3 way) { return Root.rotation * (Level * way); }
		public Vector3 ToLevel(Vector3 world) { return Quaternion.Inverse(Level) * Root.InverseTransformPoint(world); }
		public Vector3 WayToLevel(Vector3 way) { return Quaternion.Inverse(Level) * (Quaternion.Inverse(Root.rotation) * way); }
		public Pose Leveled(Pose pose) { pose.Position = Quaternion.Inverse(Level) * pose.Position; pose.Rotation = Quaternion.Inverse(Level) * pose.Rotation; return pose; }
		public Pose Placed(Pose pose) { pose.Position = Level * pose.Position; pose.Rotation = Level * pose.Rotation; return pose; }

		float hub; // the core is in here

		void FindRing()
		{
			string core = Ring.CoreOf(Model);
			if (core == null) return;
			spinner = Model.transform.Find("model"); // FreeIva hangs everything on this one, and the part spins it
			IsRing = spinner != null;
			if (!IsRing) return;
			InternalModel middle = PartLoader.GetInternalPart(core);
			Bounds size;
			hub = 0.5f;
			if (middle != null) foreach (MeshRenderer renderer in middle.GetComponentsInChildren<MeshRenderer>(true)) if (!IsMask(renderer) && PropAbove(renderer.transform, middle.transform) == null && Item.Measure(middle.transform, new[] { renderer.transform }, out size)) hub = Mathf.Max(hub, size.extents.x);
		}

		// Its walls are known now
		void MeasureRing()
		{
			float widest = 0, low = float.MaxValue, high = float.MinValue;
			List<Vector3[]> walls = new List<Vector3[]>();
			foreach (Shell shell in shells)
			{
				Matrix4x4 matrix = Root.worldToLocalMatrix * shell.Filter.transform.localToWorldMatrix;
				Vector3[] points = shell.Original.vertices;
				for (int i = 0; i < points.Length; ++i)
				{
					points[i] = matrix.MultiplyPoint3x4(points[i]);
					widest = Mathf.Max(widest, Flat(points[i]));
				}
				walls.Add(points);
			}
			foreach (Vector3[] points in walls)
			{
				foreach (Vector3 point in points)
				{
					if (Flat(point) < widest * 0.7f) continue;
					low = Mathf.Min(low, point.z);
					high = Mathf.Max(high, point.z);
				}
			}
			RingMiddle = high > low ? (low + high) / 2 : Bounds.center.z;
			List<float> heights = new List<float>();
			foreach (Seat seat in stockSeats) if (seat.Point != null) heights.Add(Flat(Root.InverseTransformPoint(seat.Point.position)));
			heights.Sort();
			ringHeight = heights.Count > 0 ? heights[heights.Count / 2] : Mathf.Max(hub + 0.5f, widest - 0.8f);
		}

		static float Flat(Vector3 at) { return Mathf.Sqrt(at.x * at.x + at.y * at.y); } // from the axle

		// Places to stand, for a first look around: at the seats, and otherwise all the way round
		public List<Vector3> Stands()
		{
			List<Vector3> stands = new List<Vector3>();
			foreach (Seat seat in stockSeats)
			{
				if (seat.Point == null) continue;
				Vector3 at = Root.InverseTransformPoint(seat.Point.position), up = UpAt(at);
				foreach (float aside in new[] { 0.8f, -0.8f, 1.4f, -1.4f }) stands.Add(new Vector3(0, 0, RingMiddle) + new Vector3(at.x, at.y, 0) + up * 0.7f + FrontAt(at) * aside);
			}
			foreach (float aside in new[] { 0, 0.35f, -0.35f }) for (int angle = 0; angle < 360; angle += 10) stands.Add(Quaternion.AngleAxis(angle, Vector3.forward) * (-Up * (ringHeight - 0.7f)) + new Vector3(0, 0, RingMiddle + aside));
			return stands;
		}

		// The game turns a cabin like this inside its part (InternalModel.Initialize)
		public static readonly Quaternion InPart = Quaternion.Euler(90, 180, 0);

		// Where the part itself would be if it stood here, around this cabin
		public void WhereIsPart(out Vector3 position, out Quaternion rotation)
		{
			position = Root.position;
			rotation = Root.rotation * Quaternion.Inverse(InPart);
		}
		public string Name { get { return Part == null || Part.partInfo == null ? Model.internalName : Part.partInfo.title + (IsCore ? " (core)" : ""); } }

		public class HatchInfo
		{
			public string Key; // what a saved layout calls it
			public string Node;
			public Transform Prop, Door;
			public FreeIvaHatch Hatch;
			public GameObject Patch; // closes the wall if this exit was taken out
			public Hole Hole; // or a copy of the wall next to it does
			public Hole Loose; // what stuck out through the patch
			public bool IsSealed, IsAjar;

			// Between two rooms of the same cabin
			public bool IsInner { get { return Hatch != null && Node == "" && !Hatch.isEvaHatch && string.IsNullOrEmpty(Hatch.airlockName) && string.IsNullOrEmpty(Hatch.dockingPortNodeName); } }

			// In the cabin's own space
			public Vector3 Outward(Room room)
			{
				if (Hatch != null && Hatch.tubeTransform != null) return room.Root.InverseTransformDirection(Hatch.tubeTransform.TransformDirection(Vector3.down));
				Vector3 away = room.Root.InverseTransformPoint(Prop.position) - room.Bounds.center;
				return NearestAxis(away);
			}
		}

		// A big mesh that may have furniture welded into it
		class Shell
		{
			public MeshFilter Filter;
			public string Id;
			public Mesh Original, Current;
			public HashSet<string> Taken = new HashSet<string>();
		}

		public static Room Of(InternalModel model)
		{
			if (model == null) return null;
			RoomTag tag = model.GetComponent<RoomTag>();
			return tag == null ? null : tag.Room;
		}

		public static Room Create(InternalModel model, Part part, bool isLive)
		{
			Room room = new Room { Model = model, Part = part, IsLive = isLive };
			room.IsCore = part != null && model.internalName == Ring.CoreOf(ModuleInteriorLayout.On(part) == null ? null : ModuleInteriorLayout.On(part).InteriorName);
			model.gameObject.AddComponent<RoomTag>().Room = room;
			room.Scan();
			room.Hatches.RemoveAll(hatch => Domes.IsOff(hatch.Prop.GetComponent<InternalProp>(), part)); // that side is switched off
			return room;
		}

		// Looks at one of the game's own cabins without touching it
		public static Room Study(InternalModel cabin)
		{
			Room room = new Room { Model = cabin };
			room.Scan();
			room.LinkSeats();
			room.FindWeldedSeats();
			return room;
		}

		// Seats that are part of the wall model, for the parts list
		void FindWeldedSeats()
		{
			foreach (Seat seat in stockSeats)
			{
				if (seat.Point == null) continue;
				foreach (Item item in Items) if (item.Seats.Contains(seat)) return; // this cabin has proper seats
			}
			foreach (Shell shell in shells)
			{
				foreach (Cluster cluster in Pieces.Find(shell.Original, Root.worldToLocalMatrix * shell.Filter.transform.localToWorldMatrix, Longest(Bounds.size), SeatPlaces()))
				{
					Vector3 size = cluster.Bounds.size;
					if (Longest(size) < 0.35f || Longest(size) > 1.05f || size.x * size.y * size.z < 0.02f) continue;
					foreach (Seat seat in stockSeats)
					{
						if (seat.Point == null) continue;
						Vector3 at = Quaternion.Inverse(seat.Point.rotation) * (Root.TransformPoint(cluster.Bounds.center) - seat.Point.position);
						if (Mathf.Abs(at.x) > 0.15f || Mathf.Abs(at.z) > 0.25f || Mathf.Abs(at.y) > 0.4f) continue;
						string id = "piece:" + shell.Id + "|" + WriteCenter(cluster.Center);
						Item item = new Item { Room = this, Id = id, Source = id, IsStock = true, Body = shell.Filter.transform, Label = "Seat" };
						item.Bounds = cluster.OwnBounds;
						item.Settle();
						item.Seats.Add(seat);
						Items.Add(item);
						break;
					}
				}
			}
		}

		// A big wall model, ready to be searched for furniture in the background
		public class Search
		{
			public string Id;
			public Transform Body;
			public Func<List<Cluster>> Work;
		}

		public List<Search> Searches()
		{
			List<Search> all = new List<Search>();
			foreach (Shell shell in shells)
			{
				Vector3[] points = shell.Original.vertices;
				int[] triangles = Pieces.AllTriangles(shell.Original);
				Matrix4x4 toRoom = Root.worldToLocalMatrix * shell.Filter.transform.localToWorldMatrix;
				float size = Longest(Bounds.size);
				List<Matrix4x4> places = SeatPlaces();
				all.Add(new Search { Id = shell.Id, Body = shell.Filter.transform, Work = () => Pieces.Find(points, triangles, toRoom, size, places) });
			}
			return all;
		}

		public Item PieceItem(Search search, Cluster cluster)
		{
			string id = "piece:" + search.Id + "|" + WriteCenter(cluster.Center);
			Item item = new Item { Room = this, Id = id, Source = id, IsStock = true, Body = search.Body, Label = Names.OfPiece(cluster.Bounds.size), Bounds = cluster.OwnBounds };
			item.Settle();
			return item;
		}

		// ---- what's in here ----

		public static bool IsMask(Renderer renderer)
		{
			if (renderer.name.StartsWith(Domes.Own, StringComparison.Ordinal)) return true;
			foreach (Material material in renderer.sharedMaterials)
			{
				if (material == null || material.shader == null) continue;
				if (material.shader.name.IndexOf("DepthMask", StringComparison.OrdinalIgnoreCase) < 0) return false;
			}
			return true;
		}

		static bool IsGlass(Renderer renderer)
		{
			Material material = renderer.sharedMaterial;
			if (material == null || material.shader == null) return true;
			string shader = material.shader.name;
			return shader.IndexOf("Transl", StringComparison.OrdinalIgnoreCase) >= 0 || shader.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0;
		}

		static readonly string[] fixedNames = { "replacement", "mask", "border", "depth", "shadowcaster", "collider", "cutout" };

		static bool IsFixedName(string name)
		{
			foreach (string word in fixedNames) if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			return false;
		}

		static bool IsHatch(InternalProp prop)
		{
			if (prop.GetComponent<FreeIvaHatch>() != null) return true;
			return prop.propName.IndexOf("Hatch", StringComparison.OrdinalIgnoreCase) >= 0 && prop.propName.IndexOf("Handle", StringComparison.OrdinalIgnoreCase) < 0;
		}

		static bool IsBelt(string name)
		{
			return name.IndexOf("Harness", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Buckle", StringComparison.OrdinalIgnoreCase) >= 0
				|| name.IndexOf("LapBelt", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("ShoulderBelt", StringComparison.OrdinalIgnoreCase) >= 0;
		}

		static T Above<T>(Transform from, Transform stop) where T : Component
		{
			for (Transform t = from; t != null && t != stop; t = t.parent)
			{
				T found = t.GetComponent<T>();
				if (found != null) return found;
			}
			return null;
		}

		static bool IsSomeoneElses(Transform from, Transform stop)
		{
			for (Transform t = from; t != null && t != stop; t = t.parent)
			{
				if (t.name.StartsWith(JoinPrefix, StringComparison.Ordinal) || t.GetComponent<Kerbal>() != null || t.GetComponent<PlacedTag>() != null || t.GetComponent<PieceTag>() != null) return true;
			}
			return false;
		}

		public static InternalProp PropAbove(Transform from, Transform stop)
		{
			for (Transform t = from; t != null && t != stop; t = t.parent)
			{
				InternalProp prop = t.GetComponent<InternalProp>();
				if (prop != null && prop.hasModel) return prop;
			}
			return null;
		}

		static string Next(Dictionary<string, int> counts, string name)
		{
			int count;
			counts.TryGetValue(name, out count);
			counts[name] = count + 1;
			return count.ToString(CultureInfo.InvariantCulture);
		}

		static float Longest(Vector3 size) { return Mathf.Max(Mathf.Abs(size.x), Mathf.Max(Mathf.Abs(size.y), Mathf.Abs(size.z))); }

		void Scan()
		{
			FindRing();
			FindSeats();

			// the cabin's own size, from its walls
			List<MeshRenderer> meshes = new List<MeshRenderer>();
			bool any = false;
			foreach (MeshRenderer renderer in Model.GetComponentsInChildren<MeshRenderer>(true))
			{
				if (PropAbove(renderer.transform, Root) != null || IsSomeoneElses(renderer.transform, Root)) continue;
				meshes.Add(renderer);
				Bounds size;
				if (IsMask(renderer) || !Item.Measure(Root, new[] { renderer.transform }, out size)) continue;
				if (any) Bounds.Encapsulate(size); else { Bounds = size; any = true; }
			}
			if (Domes.IsDome(Model)) Walkway = Domes.Space(Model); // (what's furniture depends on the other one, and that's in saved ships)
			float limit = Mathf.Min(Pieces.LargestPiece, Longest(Bounds.size) * 0.75f);

			Dictionary<string, int> counts = new Dictionary<string, int>();
			foreach (InternalProp prop in Model.props)
			{
				if (prop == null || !prop.hasModel || prop.GetComponent<PlacedTag>() != null) continue;
				string id = "prop:" + prop.propName + ":" + Next(counts, prop.propName);
				if (IsHatch(prop)) { AddHatch(prop); continue; }
				Item item = AddStock(id, "prop:" + prop.propName, prop.transform, prop.transform, Names.Pretty(prop.propName));
				if (item != null && IsBelt(prop.propName)) { Items.Remove(item); belts.Add(item); }
			}

			counts.Clear();
			HashSet<Transform> bodies = new HashSet<Transform>();
			foreach (MeshRenderer renderer in meshes)
			{
				string number = Next(counts, renderer.name), id = "mesh:" + Model.internalName + "|" + renderer.name + "|" + number;
				if (IsMask(renderer) || IsGlass(renderer) || IsFixedName(renderer.name) || !renderer.enabled) continue;
				MeshFilter filter = renderer.GetComponent<MeshFilter>();
				if (filter == null || filter.sharedMesh == null || filter.sharedMesh.vertexCount == 0 || !filter.sharedMesh.isReadable) continue;
				bool inside = false;
				for (Transform t = renderer.transform.parent; t != null && t != Root; t = t.parent) if (bodies.Contains(t)) { inside = true; break; }
				if (inside) continue;
				Bounds size;
				if (!Item.Measure(Root, new[] { renderer.transform }, out size)) continue;
				if (Longest(size.size) > limit)
				{
					shells.Add(new Shell { Filter = filter, Id = Model.internalName + "|" + renderer.name + "|" + number, Original = filter.sharedMesh, Current = filter.sharedMesh });
					continue;
				}
				if (Longest(size.size) < Pieces.SmallestPiece) continue;
				Item item = AddStock(id, id, renderer.transform, renderer.transform, Names.Pretty(renderer.name));
				if (item != null) bodies.Add(item.Body);
			}
			if (IsRing) MeasureRing();
		}

		// Everything needed before the player starts moving things around. Returns whether there's more to do.
		public bool PrepareNext()
		{
			if (SplitNext()) return true;
			LinkSeats();
			LinkBelts();
			return false;
		}

		// Loose belts belong to the seat they're on
		void LinkBelts()
		{
			for (int i = belts.Count - 1; i >= 0; --i)
			{
				Item belt = belts[i], owner = null;
				float nearest = 0.7f;
				foreach (Item item in Items)
				{
					foreach (Seat seat in item.Seats)
					{
						if (seat.Point == null) continue;
						float distance = Vector3.Distance(seat.Point.position, belt.Body.position);
						if (distance < nearest) { nearest = distance; owner = item; }
					}
				}
				if (owner == null) continue;
				owner.AddExtra(belt.Body);
				belts.RemoveAt(i);
			}
		}

		Item AddStock(string id, string source, Transform body, Transform visible, string label)
		{
			Item item = new Item { Room = this, Id = id, Source = source, IsStock = true, Body = body, Label = label };
			if (!Item.Measure(body, new[] { visible }, out item.Bounds)) return null;
			item.Settle();
			Items.Add(item);
			return item;
		}

		void AddHatch(InternalProp prop)
		{
			FreeIvaHatch hatch = prop.GetComponent<FreeIvaHatch>();
			if (hatch == null) return;
			Transform door = string.IsNullOrEmpty(hatch.doorTransformName) ? null : Find(prop.transform, hatch.doorTransformName);
			string node = hatch.attachNodeId ?? "";
			string key = node != "" ? node : !string.IsNullOrEmpty(hatch.dockingPortNodeName) ? "dock:" + hatch.dockingPortNodeName : "exit:" + hatch.airlockName;
			for (int again = 2; Hatches.Exists(other => other.Key == key); ++again) key = "exit:" + hatch.airlockName + "#" + again;
			Hatches.Add(new HatchInfo { Key = key, Node = node, Prop = prop.transform, Door = door, Hatch = hatch });
		}

		public static Transform Find(Transform root, string name)
		{
			if (root.name == name) return root;
			foreach (Transform child in root)
			{
				Transform found = Find(child, name);
				if (found != null) return found;
			}
			return null;
		}

		// ---- exits ----

		static readonly System.Reflection.FieldInfo blockedField = typeof(FreeIvaHatch).GetField("m_blockedProp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

		// The cabin's own walls and whatever is cut out of them
		public IEnumerable<MeshRenderer> WallRenderers()
		{
			foreach (MeshRenderer renderer in Tree.Under<MeshRenderer>(Model.transform))
			{
				MeshFilter filter = renderer.GetComponent<MeshFilter>();
				if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable || !renderer.enabled || IsMask(renderer) || IsGlass(renderer)) continue;
				if (PropAbove(renderer.transform, Root) != null || renderer.name.StartsWith("InteriorBuilder patch", StringComparison.Ordinal)) continue;
				yield return renderer;
			}
		}

		// Everything that's part of the cabin itself, also black shapes that only hide what's behind the walls
		public List<MeshRenderer> Fixed()
		{
			List<MeshRenderer> found = new List<MeshRenderer>();
			foreach (MeshRenderer renderer in Model.GetComponentsInChildren<MeshRenderer>(true))
			{
				MeshFilter filter = renderer.GetComponent<MeshFilter>();
				if (filter != null && filter.sharedMesh != null && filter.sharedMesh.isReadable && PropAbove(renderer.transform, Root) == null && !renderer.name.StartsWith("InteriorBuilder", StringComparison.Ordinal)) found.Add(renderer);
			}
			return found;
		}

		// Whether this leads into another cabin
		bool LeadsSomewhere(HatchInfo hatch)
		{
			Part next;
			AttachNode arrival;
			if (!Passage.Find(Part, hatch.Node, out next, out arrival)) return Passage.PortAt(Part, hatch.Node) != null;
			InternalModel cabin = PartLoader.GetInternalPart(ModuleInteriorLayout.On(next).InteriorName);
			if (cabin == null) return false;
			// some cabins have no hatch on that side: then this is still a way outside
			foreach (FreeIvaHatch facing in cabin.GetComponentsInChildren<FreeIvaHatch>(true)) if (facing.attachNodeId == arrival.id) return true;
			return false;
		}

		// After loading: take out the exits the player didn't want
		public void SealExits()
		{
			foreach (HatchInfo hatch in Hatches) if (Sealed.Contains(hatch.Key) && !LeadsSomewhere(hatch)) Seal(hatch, true);
		}

		public void Seal(HatchInfo hatch, bool on)
		{
			if (on) Sealed.Add(hatch.Key); else Sealed.Remove(hatch.Key);
			if (hatch.IsSealed == on || hatch.Prop == null) return;
			hatch.IsSealed = on;
			InternalModuleFreeIva module = IsLive ? InternalModuleFreeIva.GetForModel(Model) : null;
			InternalProp plug = blockedField == null || hatch.Hatch == null ? null : blockedField.GetValue(hatch.Hatch) as InternalProp;
			if (on)
			{
				try
				{
					if (hatch.Hole == null) hatch.Hole = Cover.Make(this, hatch, hatch.Outward(this)); else hatch.Hole.Show(true);
					if (hatch.Hole == null && hatch.Patch != null)
					{
						hatch.Patch.SetActive(true);
						if (hatch.Loose != null) hatch.Loose.Show(true);
					}
					else if (hatch.Hole == null)
					{
						hatch.Patch = WallPatch.Make(this, hatch, hatch.Outward(this));
						hatch.Loose = Cover.Clear(this, hatch.Patch);
					}
				}
				catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't close the wall: " + error); }
				if (module != null) module.Hatches.Remove(hatch.Hatch); // as far as FreeIva knows, there is no exit here
				if (IsLive && hatch.Hatch != null) hatch.Hatch.enabled = false;
				if (plug != null) plug.gameObject.SetActive(false);
				hatch.Prop.gameObject.SetActive(false);
				return;
			}
			if (hatch.Hole != null) hatch.Hole.Show(false);
			if (hatch.Loose != null) hatch.Loose.Show(false);
			if (hatch.Patch != null) hatch.Patch.SetActive(false);
			hatch.Prop.gameObject.SetActive(true);
			if (!IsLive || hatch.Hatch == null) return;
			hatch.Hatch.enabled = true;
			if (module != null && !module.Hatches.Contains(hatch.Hatch)) module.Hatches.Add(hatch.Hatch);
			hatch.Hatch.RefreshConnection();
		}

		// Gives a wall another shape, and remembers that it was us
		public void Swap(MeshFilter filter, Mesh mesh)
		{
			foreach (Shell shell in shells) if (shell.Filter == filter) shell.Current = mesh;
			filter.sharedMesh = mesh;
		}

		// The thing this belongs to, if the player can pick it up
		public Item ItemWith(Transform piece)
		{
			foreach (Item item in Items) if (item.Body != null && (piece == item.Body || piece.IsChildOf(item.Body))) return item;
			return null;
		}

		// ---- seats ----

		void FindSeats()
		{
			Vector3 up = Vector3.zero, front = Vector3.zero;
			for (int i = 0; i < Model.seats.Count; ++i)
			{
				InternalSeat seat = Model.seats[i];
				if (seat == null || seat.GetComponent<PlacedTag>() != null) continue;
				Transform point = PointOf(seat, Root);
				if (point == null) { stockSeats.Add(new Seat { Live = IsLive ? seat : null, StockIndex = i }); continue; }
				stockSeats.Add(new Seat { Point = point, Live = IsLive ? seat : null, StockIndex = i });
				up += Root.InverseTransformDirection(point.up);
				front += Root.InverseTransformDirection(point.forward);
			}
			if (IsRing) { Up = Vector3.up; Front = Vector3.right; return; } // at its lowest point, and looking along the ring
			if (up.sqrMagnitude > 0.01f) Up = NearestAxis(up);
			else IsUpGuessed = true;
			front -= Up * Vector3.Dot(front, Up);
			if (front.sqrMagnitude > 0.2f) Front = NearestAxis(front);
			else if (Mathf.Abs(Vector3.Dot(Front, Up)) > 0.5f) Front = Vector3.up;
		}

		// Tubes, hubs and adapters have no seats that say which way is up. There it's the same way as in the cabins they're joined to,
		// so the floor stays the floor when you go from one into the next.
		public static void SettleUps(List<Room> rooms)
		{
			Dictionary<Part, Vector3> ups = new Dictionary<Part, Vector3>(); // in the world
			Queue<Part> next = new Queue<Part>();
			foreach (Room room in rooms)
			{
				if (room.Part == null || room.IsRing) continue;
				if (room.IsUpGuessed && !room.StandsOnGround()) continue;
				if (ups.ContainsKey(room.Part)) continue;
				ups.Add(room.Part, room.Root.rotation * room.Up);
				next.Enqueue(room.Part);
			}
			while (next.Count > 0)
			{
				Part part = next.Dequeue();
				List<Part> joined = new List<Part>(part.children);
				if (part.parent != null) joined.Add(part.parent);
				foreach (Part other in joined)
				{
					if (other == null || ups.ContainsKey(other)) continue;
					Vector3 up = ups[part];
					foreach (Room room in rooms)
					{
						if (room.Part != other || !room.IsUpGuessed) continue;
						room.TurnUp(NearestAxis(Quaternion.Inverse(room.Root.rotation) * up));
						up = room.Root.rotation * room.Up;
					}
					ups.Add(other, up);
					next.Enqueue(other);
				}
			}
			foreach (Room room in rooms) // the middle of a ring that nobody sits in
			{
				Vector3 up;
				if (room.IsUpGuessed && room.Part != null && ups.TryGetValue(room.Part, out up)) room.TurnUp(NearestAxis(Quaternion.Inverse(room.Root.rotation) * up));
			}
		}

		void TurnUp(Vector3 up)
		{
			Up = up;
			if (Mathf.Abs(Vector3.Dot(Front, Up)) > 0.5f) Front = Mathf.Abs(Up.y) > 0.5f ? Vector3.back : Vector3.up;
		}

		// A dome: something to stand it on, nothing on top, and doors only around its sides
		bool StandsOnGround()
		{
			AttachNode bottom = Part.FindAttachNode("bottom");
			if (bottom == null || Part.FindAttachNode("top") != null || Hatches.Count == 0) return false;
			Vector3 up = NearestAxis(Quaternion.Inverse(InPart) * -bottom.orientation);
			foreach (HatchInfo hatch in Hatches) if (!hatch.IsInner && Mathf.Abs(Vector3.Dot(hatch.Outward(this), up)) > 0.5f) return false;
			TurnUp(up);
			return true;
		}

		public static Transform PointOf(InternalSeat seat, Transform root)
		{
			if (seat.seatTransform != null) return seat.seatTransform;
			if (string.IsNullOrEmpty(seat.seatTransformName)) return null;
			return Find(seat.internalProp != null && seat.internalProp.hasModel ? seat.internalProp.transform : root, seat.seatTransformName);
		}

		public static Vector3 NearestAxis(Vector3 v)
		{
			float x = Mathf.Abs(v.x), y = Mathf.Abs(v.y), z = Mathf.Abs(v.z);
			if (x > y && x > z) return new Vector3(Mathf.Sign(v.x), 0, 0);
			return y >= z ? new Vector3(0, Mathf.Sign(v.y), 0) : new Vector3(0, 0, Mathf.Sign(v.z));
		}

		void LinkSeats()
		{
			foreach (Seat seat in stockSeats)
			{
				if (seat.Point == null) continue;
				bool linked = false;
				foreach (Item item in Items) if (item.Seats.Contains(seat)) { linked = true; break; }
				if (linked) continue;

				Item best = null;
				float nearest = float.MaxValue;
				Vector3 lap = seat.Point.position + seat.Point.up * 0.15f;
				foreach (Item item in Items)
				{
					if (!item.IsStock || item.Gone) continue;
					if (item.Seats.Count > 0 && !seat.Point.IsChildOf(item.Body) && item.Body.parent != seat.Point) continue;
					if (seat.Point.IsChildOf(item.Body) || (item.Body.parent == seat.Point && seat.Point != Root)) { best = item; break; }
					Vector3 scale = item.Body.lossyScale;
					Vector3 size = Vector3.Scale(item.Bounds.size, scale);
					if (Longest(size) < 0.25f || Longest(size) > 2.2f) continue;
					Bounds near = item.Bounds;
					near.Expand(new Vector3(0.24f / Mathf.Max(0.01f, Mathf.Abs(scale.x)), 0.24f / Mathf.Max(0.01f, Mathf.Abs(scale.y)), 0.24f / Mathf.Max(0.01f, Mathf.Abs(scale.z))));
					if (!near.Contains(item.Body.InverseTransformPoint(lap)) && !near.Contains(item.Body.InverseTransformPoint(seat.Point.position))) continue;
					float distance = Vector3.Distance(item.Center, lap);
					if (Longest(size) < 0.45f) distance += 0.3f; // rather the chair than the bag next to it
					if (distance < nearest) { nearest = distance; best = item; }
				}
				if (best == null) continue;
				best.Seats.Add(seat);
				if (best.Id.StartsWith("piece:", StringComparison.Ordinal)) best.Label = "Seat";
			}
		}

		// Tells the game which seats there are now, and everyone sitting which number theirs has
		public void UpdateSeats()
		{
			if (!IsLive) return;
			List<InternalSeat> seats = new List<InternalSeat>();
			HashSet<InternalSeat> gone = new HashSet<InternalSeat>();
			foreach (Item item in Items) if (item.Gone) foreach (Seat seat in item.Seats) if (seat.Live != null) gone.Add(seat.Live);
			foreach (Seat seat in stockSeats) if (seat.Live != null && !gone.Contains(seat.Live)) seats.Add(seat.Live);
			foreach (Item item in Items) if (!item.IsStock && !item.Gone) foreach (Seat seat in item.Seats) if (seat.Live != null) seats.Add(seat.Live);
			Model.seats.Clear();
			Model.seats.AddRange(seats);
			for (int i = 0; i < seats.Count; ++i)
			{
				ProtoCrewMember crew = seats[i].crew;
				if (seats[i].taken && crew != null && crew.seat == seats[i]) crew.seatIdx = i;
			}
		}

		public int SeatCount
		{
			get
			{
				int count = 0;
				foreach (Seat seat in stockSeats) if (seat.Point != null || seat.Live != null) ++count;
				foreach (Item item in Items)
				{
					if (item.IsStock && item.Gone) count -= item.Seats.Count;
					if (!item.IsStock && !item.Gone) count += item.Seats.Count;
				}
				return count;
			}
		}

		// ---- furniture welded into the walls ----

		public bool HasUnsplit { get { foreach (Shell shell in shells) if (!shell.Taken.Contains("*")) return true; return false; } }

		// Cuts out every loose bit, or only the ones a saved layout mentions. Returns whether there's more to do.
		public bool SplitNext(HashSet<string> only = null)
		{
			foreach (Shell shell in shells)
			{
				if (shell.Taken.Contains("*") || shell.Filter == null) continue;
				if (only == null) { shell.Taken.Add("*"); Split(shell, null); return true; }
				string prefix = "piece:" + shell.Id + "|";
				List<Vector3> wanted = new List<Vector3>();
				foreach (string id in only) if (id.StartsWith(prefix, StringComparison.Ordinal)) wanted.Add(ReadCenter(id.Substring(prefix.Length)));
				if (wanted.Count > 0) Split(shell, wanted);
			}
			return false;
		}

		static Vector3 ReadCenter(string text)
		{
			string[] parts = text.Split(',');
			float x = 0, y = 0, z = 0;
			if (parts.Length == 3)
			{
				float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x);
				float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y);
				float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z);
			}
			return new Vector3(x, y, z);
		}

		static string WriteCenter(Vector3 center)
		{
			return string.Format(CultureInfo.InvariantCulture, "{0:0.###},{1:0.###},{2:0.###}", center.x, center.y, center.z);
		}

		List<Matrix4x4> SeatPlaces()
		{
			List<Matrix4x4> places = new List<Matrix4x4>();
			foreach (Seat seat in stockSeats)
			{
				if (seat.Point != null) places.Add(Root.worldToLocalMatrix * Matrix4x4.TRS(seat.Point.position, seat.Point.rotation, Vector3.one));
			}
			return places;
		}

		static Cluster Nearest(List<Cluster> clusters, Vector3 center)
		{
			Cluster best = null;
			float nearest = 0.03f;
			foreach (Cluster cluster in clusters)
			{
				float distance = Vector3.Distance(cluster.Center, center);
				if (distance < nearest) { nearest = distance; best = cluster; }
			}
			return best;
		}

		void Split(Shell shell, List<Vector3> wanted)
		{
			MeshRenderer renderer = shell.Filter.GetComponent<MeshRenderer>();
			Mesh mesh = shell.Filter.sharedMesh;
			List<Cluster> clusters = Pieces.Find(mesh, Root.worldToLocalMatrix * shell.Filter.transform.localToWorldMatrix, Longest(Bounds.size), SeatPlaces());
			if (wanted != null)
			{
				List<Cluster> chosen = new List<Cluster>();
				foreach (Vector3 center in wanted)
				{
					Cluster cluster = Nearest(clusters, center);
					if (cluster != null && !chosen.Contains(cluster)) chosen.Add(cluster);
				}
				clusters = chosen;
			}
			if (clusters.Count == 0) return;

			MeshCopier copier = new MeshCopier(mesh);
			HashSet<int> taken = new HashSet<int>();
			foreach (Cluster cluster in clusters)
			{
				string id = "piece:" + shell.Id + "|" + WriteCenter(cluster.Center);
				foreach (int t in cluster.Triangles) taken.Add(t);
				GameObject piece = MakePiece(copier.Take(cluster.Triangles), renderer);
				AddStock(id, id, piece.transform, piece.transform, Names.OfPiece(cluster.Bounds.size));
			}
			shell.Current = shell.Filter.sharedMesh = copier.Leave(taken);
		}

		static GameObject MakePiece(Mesh mesh, MeshRenderer like)
		{
			GameObject piece = new GameObject("InteriorBuilder piece") { layer = like.gameObject.layer };
			piece.AddComponent<PieceTag>();
			piece.AddComponent<MeshFilter>().sharedMesh = mesh;
			MeshRenderer renderer = piece.AddComponent<MeshRenderer>();
			renderer.sharedMaterials = like.sharedMaterials;
			renderer.shadowCastingMode = like.shadowCastingMode;
			renderer.receiveShadows = like.receiveShadows;
			piece.transform.SetParent(like.transform.parent, false);
			piece.transform.localPosition = like.transform.localPosition;
			piece.transform.localRotation = like.transform.localRotation;
			piece.transform.localScale = like.transform.localScale;
			return piece;
		}

		// ---- things the player adds ----

		public Item Add(string source, SitSpot sit, bool forShow)
		{
			GameObject body = MakeBody(source, forShow || !IsLive, Model, this);
			if (body == null) return null;
			body.AddComponent<PlacedTag>();
			Item item = new Item { Room = this, Id = source, Source = source, Body = body.transform, Label = Names.OfSource(source) };
			body.transform.SetParent(Root, false);
			body.transform.localPosition = Vector3.zero;
			body.transform.localRotation = Quaternion.identity;
			if (!Item.Measure(body.transform, new[] { body.transform }, out item.Bounds)) item.Bounds = new Bounds(Vector3.zero, Vector3.one * 0.1f);
			item.Settle();
			Ladders.Equip(this, body, source);
			item.Sit = sit;
			if (sit != null && !IsCore) AddSeat(item, sit, IsLive && !forShow); // the game only knows about seats in the ring
			if (IsLive && !forShow && !isLoading) body.GetComponent<InternalProp>().OnAwake(); // while loading, the game does this
			Items.Add(item);
			Lamp.Put(item);
			return item;
		}

		// FreeIva's ladders belong to a prop. This one is part of the cabin, so give it one.
		public void RigAlone(GameObject hold)
		{
			Transform body = hold.transform.parent;
			GameObject holder = new GameObject("InteriorBuilder ladder prop");
			InternalProp prop = holder.AddComponent<InternalProp>();
			prop.propName = "InteriorBuilder";
			prop.hasModel = true;
			Adopt(prop, Model, true);
			holder.transform.SetParent(body, false);
			hold.transform.SetParent(holder.transform, false);
			Structure.Rig(prop);
		}

		// Something that comes with the cabin, but that we put there. The player can move it or take it away like the rest.
		// "at" is where the middle of its underside goes.
		public Item AddFixture(string id, string source, Vector3 at, Quaternion rotation, float scale, bool isSolid)
		{
			GameObject body = MakeBody(source, true, null, null);
			if (body == null) return null;
			body.transform.SetParent(Root, false);
			body.name = "InteriorBuilder fixture";
			body.AddComponent<PieceTag>();
			Item item = new Item { Room = this, Id = id, Source = source, IsStock = true, Body = body.transform, Label = Names.OfSource(source) };
			body.transform.localPosition = Vector3.zero;
			body.transform.localRotation = Quaternion.identity;
			if (!Item.Measure(body.transform, new[] { body.transform }, out item.Bounds)) item.Bounds = new Bounds(Vector3.zero, Vector3.one * 0.1f);
			item.Settle();
			Vector3 low = Vector3.one * float.MaxValue, high = -low;
			for (int i = 0; i < 8; ++i)
			{
				Vector3 corner = rotation * (Vector3.Scale(item.Bounds.center + Vector3.Scale(item.Bounds.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)), body.transform.localScale) * scale);
				low = Vector3.Min(low, corner);
				high = Vector3.Max(high, corner);
			}
			item.Put(new Pose { Position = at - new Vector3((low.x + high.x) / 2, low.y, (low.z + high.z) / 2), Rotation = rotation, Scale = scale });
			item.Home = item.Now;
			if (isSolid)
			{
				GameObject solid = new GameObject("InteriorBuilder solid") { layer = 16 };
				solid.transform.SetParent(body.transform, false);
				BoxCollider box = solid.AddComponent<BoxCollider>();
				box.center = item.Bounds.center;
				box.size = item.Bounds.size;
			}
			Items.Add(item);
			return item;
		}

		// Something placed and then undone or thrown away
		public void Forget(Item item)
		{
			Items.Remove(item);
			if (item.Body == null) return;
			InternalProp prop = item.Body.GetComponent<InternalProp>();
			if (prop != null) Model.props.Remove(prop);
			UnityEngine.Object.Destroy(item.Body.gameObject);
		}

		void AddSeat(Item item, SitSpot sit, bool live)
		{
			Seat seat = new Seat();
			InternalProp prop = item.Body.GetComponent<InternalProp>();
			InternalSeat own = live && prop != null ? prop.GetComponent<InternalSeat>() : null;
			if (own != null && PointOf(own, item.Body) != null)
			{
				seat.Point = PointOf(own, item.Body);
				seat.Live = own;
			}
			else
			{
				GameObject point = new GameObject("InteriorBuilder seat");
				point.transform.SetParent(item.Body, false);
				point.transform.localPosition = sit.Position;
				point.transform.localRotation = sit.Rotation;
				seat.Point = point.transform;
				if (live && prop != null)
				{
					ConfigNode node = new ConfigNode("MODULE");
					node.AddValue("name", "InternalSeat");
					node.AddValue("seatTransformName", point.name);
					node.AddValue("allowCrewHelmet", sit.Helmet);
					node.AddValue("kerbalScale", ConfigNode.WriteVector(sit.KerbalScale));
					node.AddValue("kerbalOffset", ConfigNode.WriteVector(sit.KerbalOffset));
					node.AddValue("kerbalEyeOffset", ConfigNode.WriteVector(sit.EyeOffset));
					seat.Live = prop.AddModule(node) as InternalSeat;
					if (seat.Live != null) seat.Live.seatTransform = seat.Point;
				}
			}
			item.Seats.Add(seat);
		}

		// Makes the object itself. "forShow" leaves out everything that does something, like working screens.
		public static GameObject MakeBody(string source, bool forShow, InternalModel owner, Room room)
		{
			try
			{
				if (source.StartsWith("prop:", StringComparison.Ordinal)) return MakeProp(source.Substring(5), forShow, owner);
				GameObject visible = Structure.Is(source) ? Structure.Make(source, room == null ? null : room.Part) : MakeCopy(source);
				if (visible == null) return null;

				GameObject body = new GameObject(visible.name);
				body.SetActive(false);
				body.layer = visible.layer;
				visible.transform.SetParent(body.transform, false);
				visible.transform.localPosition = Vector3.zero;
				visible.transform.localRotation = Quaternion.identity;
				InternalProp prop = body.AddComponent<InternalProp>();
				prop.propName = "InteriorBuilder";
				prop.hasModel = true;
				Adopt(prop, owner, forShow);
				if (Structure.Is(source))
				{
					// something in hand shouldn't push anyone around
					if (owner == null) foreach (Collider collider in body.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(collider);
					else if (!forShow && Structure.Read(source).IsLadder) Structure.Rig(prop);
				}
				body.SetActive(true);
				return body;
			}
			catch (Exception error)
			{
				Debug.LogError("[FreeBuildIVA] couldn't make " + source + ": " + error);
				return null;
			}
		}

		static void Adopt(InternalProp prop, InternalModel owner, bool forShow)
		{
			prop.internalModel = owner;
			if (owner == null) return;
			prop.transform.SetParent(owner.transform, false);
			if (forShow) return;
			prop.propID = owner.props.Count;
			owner.props.Add(prop);
		}

		static GameObject MakeProp(string name, bool forShow, InternalModel owner)
		{
			InternalProp prefab = PrefabOf(name);
			if (prefab == null) return null;
			InternalProp prop = UnityEngine.Object.Instantiate(prefab); // comes out switched off, like the original
			prop.gameObject.name = name;
			if (forShow) Strip(prop.gameObject);
			Adopt(prop, owner, forShow);
			prop.gameObject.SetActive(true);
			return prop.gameObject;
		}

		public static InternalProp PrefabOf(string name)
		{
			foreach (InternalProp prop in PartLoader.Instance.internalProps) if (prop != null && prop.propName == name) return prop;
			return null;
		}

		// Leaves only what you can see
		public static void Strip(GameObject body, bool keepHatches = false)
		{
			foreach (InternalModule module in body.GetComponentsInChildren<InternalModule>(true))
			{
				if (keepHatches && module is FreeIvaHatch) module.enabled = false; // still says where the door is
				else UnityEngine.Object.DestroyImmediate(module);
			}
			foreach (AudioSource audio in body.GetComponentsInChildren<AudioSource>(true)) UnityEngine.Object.DestroyImmediate(audio);
			foreach (InternalProp prop in body.GetComponentsInChildren<InternalProp>(true)) prop.internalModules.Clear();
		}

		static Mesh lastSplit;
		static List<Cluster> lastClusters;
		static MeshCopier lastCopier;

		// A copy of something that's part of a cabin's model
		static GameObject MakeCopy(string source)
		{
			if (source.StartsWith("part:", StringComparison.Ordinal)) return ShipParts.Copy(source.Substring(5));
			if (Device.Is(source)) return ShipParts.Copy(source.Substring(Device.Prefix.Length));
			int colon = source.IndexOf(':');
			string[] parts = source.Substring(colon + 1).Split('|');
			if (colon < 0 || parts.Length < 3) return null;
			InternalModel cabin = null;
			foreach (InternalModel model in PartLoader.Instance.internalParts) if (model != null && model.internalName == parts[0]) cabin = model;
			int number;
			if (cabin == null || !int.TryParse(parts[2], out number)) return null;

			MeshRenderer found = null;
			foreach (MeshRenderer renderer in cabin.GetComponentsInChildren<MeshRenderer>(true))
			{
				if (renderer.name == parts[1] && PropAbove(renderer.transform, cabin.transform) == null && number-- == 0) { found = renderer; break; }
			}
			if (found == null) return null;

			Vector3 scale = found.transform.lossyScale;
			GameObject copy;
			if (parts.Length > 3)
			{
				Mesh mesh = found.GetComponent<MeshFilter>().sharedMesh;
				Room room = new Room { Model = cabin };
				room.Scan();
				// many pieces come out of the same model, so remember the last one
				if (lastSplit != mesh)
				{
					lastClusters = Pieces.Find(mesh, cabin.transform.worldToLocalMatrix * found.transform.localToWorldMatrix, Longest(room.Bounds.size), room.SeatPlaces());
					lastCopier = new MeshCopier(mesh);
					lastSplit = mesh;
				}
				Cluster cluster = Nearest(lastClusters, ReadCenter(parts[3]));
				if (cluster == null) return null;
				copy = MakePiece(lastCopier.Take(cluster.Triangles), found);
				copy.transform.SetParent(null, false);
				UnityEngine.Object.DestroyImmediate(copy.GetComponent<PieceTag>());
			}
			else
			{
				copy = UnityEngine.Object.Instantiate(found.gameObject);
				Strip(copy);
			}
			copy.name = parts[1];
			copy.transform.localScale = scale;
			return copy;
		}

		// ---- saving and loading ----

		public Layout Write()
		{
			Layout layout = new Layout { Interior = Model.internalName, Ways = new Dictionary<string, int>(Ways), Doors = new Dictionary<string, bool>(Doors), Sealed = new HashSet<string>(Sealed) };
			foreach (Item item in Items)
			{
				Pose now = item.Now;
				if (item.IsStock)
				{
					if (item.Gone) layout.Changes.Add(new Change { Kind = ChangeKind.Removed, Item = item.Id, Seats = item.Seats.Count, StockSeats = NumbersOf(item) });
					else if (item.HasMoved) layout.Changes.Add(new Change { Kind = ChangeKind.Moved, Item = item.Id, Position = now.Position, Rotation = now.Rotation, Scale = item.Scale, StockSeats = NumbersOf(item) });
				}
				else if (!item.Gone)
				{
					layout.Changes.Add(new Change { Kind = ChangeKind.Added, Item = item.Source, Position = now.Position, Rotation = now.Rotation, Scale = item.Scale, Seats = item.Seats.Count, Sit = item.Sit, Device = item.Device });
				}
			}
			foreach (Change change in missing) layout.Changes.Add(change.Copy());
			return layout;
		}

		static List<int> NumbersOf(Item item)
		{
			List<int> numbers = new List<int>();
			foreach (Seat seat in item.Seats) numbers.Add(seat.StockIndex);
			return numbers;
		}

		public void Apply(Layout layout, bool isLoading)
		{
			if (layout == null) return;
			Ways = new Dictionary<string, int>(layout.Ways);
			Doors = new Dictionary<string, bool>(layout.Doors);
			Sealed = new HashSet<string>(layout.Sealed);
			this.isLoading = isLoading;
			HashSet<string> pieces = new HashSet<string>();
			foreach (Change change in layout.Changes) if (change.Kind != ChangeKind.Added && change.Item.StartsWith("piece:", StringComparison.Ordinal)) pieces.Add(change.Item);
			if (pieces.Count > 0) SplitNext(pieces);

			Dictionary<string, Item> byId = new Dictionary<string, Item>();
			foreach (Item item in Items) if (item.IsStock) byId[item.Id] = item;
			foreach (Change change in layout.Changes)
			{
				Item item;
				if (change.Kind == ChangeKind.Added) item = Add(change.Item, change.Sit, false);
				else if (!byId.TryGetValue(change.Item, out item)) item = NearestPiece(change.Item);
				if (item == null)
				{
					// keep it in the file: the mod it came from may just be missing today
					missing.Add(change);
					Debug.LogWarning("[FreeBuildIVA] " + Model.internalName + ": can't find " + change.Item);
					continue;
				}
				if (change.Kind == ChangeKind.Added) item.Sit = change.Sit; else GiveSeats(item, change.StockSeats);
				if (change.Device != null) item.Equip(change.Device);
				if (change.Kind == ChangeKind.Removed)
				{
					Pose pose = item.Now;
					pose.Gone = true;
					item.Put(pose);
				}
				else item.Put(new Pose { Position = change.Position, Rotation = change.Rotation, Scale = change.Scale });
			}
			LinkBelts();
			foreach (Item item in Items) if (item.IsStock && item.Gone) item.Put(item.Now); // belts of removed seats go too
			UpdateSeats();
			this.isLoading = false;
		}

		void GiveSeats(Item item, List<int> numbers)
		{
			foreach (Seat seat in stockSeats)
			{
				if (seat.Point == null || !numbers.Contains(seat.StockIndex) || item.Seats.Contains(seat)) continue;
				foreach (Item other in Items) other.Seats.Remove(seat);
				item.Seats.Add(seat);
			}
		}

		Item NearestPiece(string id)
		{
			if (!id.StartsWith("piece:", StringComparison.Ordinal)) return null;
			int cut = id.LastIndexOf('|');
			Vector3 center = ReadCenter(id.Substring(cut + 1));
			foreach (Item item in Items)
			{
				if (item.IsStock && item.Id.Length > cut && string.CompareOrdinal(item.Id, 0, id, 0, cut + 1) == 0 && Vector3.Distance(ReadCenter(item.Id.Substring(cut + 1)), center) < 0.03f) return item;
			}
			return null;
		}

		// If another mod swapped a wall model back in, take the furniture out of it again
		public bool Recheck()
		{
			bool found = false;
			foreach (Shell shell in shells)
			{
				if (shell.Filter == null || shell.Current == shell.Original || shell.Filter.sharedMesh == shell.Current || shell.Filter.sharedMesh == null) continue;
				string prefix = "piece:" + shell.Id + "|";
				List<Vector3> centers = new List<Vector3>();
				foreach (Item item in Items) if (item.IsStock && item.Id.StartsWith(prefix, StringComparison.Ordinal)) centers.Add(ReadCenter(item.Id.Substring(prefix.Length)));
				Mesh mesh = shell.Filter.sharedMesh;
				HashSet<int> taken = new HashSet<int>();
				List<Cluster> clusters = Pieces.Find(mesh, Root.worldToLocalMatrix * shell.Filter.transform.localToWorldMatrix, Longest(Bounds.size), SeatPlaces());
				foreach (Vector3 center in centers)
				{
					Cluster cluster = Nearest(clusters, center);
					if (cluster != null) foreach (int t in cluster.Triangles) taken.Add(t);
				}
				shell.Current = shell.Filter.sharedMesh = taken.Count == 0 ? mesh : new MeshCopier(mesh).Leave(taken);
				found = true;
			}
			List<Hole> holes = new List<Hole>(Cuts);
			foreach (HatchInfo hatch in Hatches)
			{
				if (hatch.Hole != null) holes.Add(hatch.Hole);
				if (hatch.Loose != null) holes.Add(hatch.Loose);
			}
			foreach (Hole hole in holes)
			{
				foreach (KeyValuePair<MeshFilter, Mesh> pair in new List<KeyValuePair<MeshFilter, Mesh>>(hole.Seen))
				{
					if (pair.Key == null || pair.Key.sharedMesh == null || pair.Key.sharedMesh == pair.Value || !pair.Key.sharedMesh.isReadable) continue;
					found |= Cover.CutAgain(this, hole, pair.Key);
				}
			}
			return found;
		}
	}
}
