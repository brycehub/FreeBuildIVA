using System;
using System.Collections.Generic;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Some cabins have an elevator modelled in that never moved. This cuts it loose and lets it ride.
	// Which cabins, and where the platform is, comes from the INTERIORBUILDER_ELEVATOR entries in Elevators.cfg.
	public class Elevator : Ride
	{
		const int Interior = 20;
		const float Speed = 0.35f, Reach = 0.95f;

		Bounds plate; // the part you stand on, when it's up
		float depth, now, goal; // how far down it goes, and is
		readonly List<Vector3> buttons = new List<Vector3>();

		public bool IsMoving { get { return now != goal; } }
		public bool IsDown { get { return goal > 0; } }

		static ConfigNode ConfigFor(string interior)
		{
			foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FREEBUILDIVA_ELEVATOR")) if (node.GetValue("interior") == interior) return node;
			return null;
		}

		public static bool IsIn(InternalModel model) { return model != null && ConfigFor(model.internalName) != null; }

		static bool Read(ConfigNode node, string name, out Bounds box)
		{
			box = new Bounds();
			ConfigNode entry = node.GetNode(name);
			return entry != null && Read(entry, out box);
		}

		static bool Read(ConfigNode entry, out Bounds box)
		{
			Vector3 low = Vector3.zero, high = Vector3.zero;
			box = new Bounds();
			if (!entry.TryGetValue("min", ref low) || !entry.TryGetValue("max", ref high)) return false;
			box.SetMinMax(low, high);
			return true;
		}

		public static void Install(Room room)
		{
			ConfigNode node = ConfigFor(room.Model.internalName);
			if (node == null || room.Root.GetComponentInChildren<Elevator>(true) != null) return;
			Bounds moving, plate;
			float depth = 0;
			if (!Read(node, "MOVING", out moving) || !Read(node, "PLATE", out plate) || !node.TryGetValue("depth", ref depth)) return;

			GameObject platform = new GameObject("InteriorBuilder elevator");
			platform.transform.SetParent(room.Root, false);
			platform.AddComponent<PieceTag>();
			if (!Detach(room, moving, platform.transform)) { Destroy(platform); return; } // another version of this cabin
			// the hole has exactly the shape of the platform
			List<Vector2> outline = OutlineOf(platform.transform, room.Root, plate);
			if (outline.Count < 3) { Destroy(platform); return; }
			room.Cuts.Add(Cover.Remove(room, Region.Prism(Grow(outline, 0.0015f), moving.min.y, plate.max.y + 0.03f)));
			Rim(room, Grow(outline, 0.0011f), node);
			OpenFloor(room, plate);

			GameObject solid = new GameObject("InteriorBuilder solid") { layer = Kerbals };
			solid.transform.SetParent(platform.transform, false);
			BoxCollider box = solid.AddComponent<BoxCollider>();
			box.center = plate.center;
			box.size = plate.size;
			Rigidbody body = platform.AddComponent<Rigidbody>();
			body.isKinematic = true;
			body.useGravity = false;

			Elevator elevator = platform.AddComponent<Elevator>();
			elevator.room = room;
			elevator.plate = plate;
			elevator.depth = depth;
			foreach (ConfigNode entry in node.GetNodes("BUTTON"))
			{
				Bounds button;
				if (!Read(entry, out button)) continue;
				elevator.buttons.Add(button.center);
				GameObject press = new GameObject("InteriorBuilder elevator button") { layer = Interior };
				press.transform.SetParent(room.Root, false);
				BoxCollider area = press.AddComponent<BoxCollider>();
				area.isTrigger = true;
				area.center = button.center;
				area.size = button.size + Vector3.one * 0.03f;
				press.AddComponent<ElevatorButton>().Ride = elevator;
			}
		}

		// Takes everything inside the box out of the wall model and hangs it on the platform
		static bool Detach(Room room, Bounds box, Transform platform)
		{
			bool any = false;
			foreach (MeshRenderer renderer in new List<MeshRenderer>(room.WallRenderers()))
			{
				MeshFilter filter = renderer.GetComponent<MeshFilter>();
				Mesh mesh = filter.sharedMesh;
				Matrix4x4 matrix = room.Root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
				if (!box.Intersects(WallPatch.Transformed(mesh.bounds, matrix))) continue;
				Vector3[] points = mesh.vertices;
				int[] triangles = Pieces.AllTriangles(mesh);
				HashSet<int> chosen = new HashSet<int>();
				for (int i = 0; i + 2 < triangles.Length; i += 3)
				{
					if (box.Contains(matrix.MultiplyPoint3x4(points[triangles[i]])) && box.Contains(matrix.MultiplyPoint3x4(points[triangles[i + 1]])) && box.Contains(matrix.MultiplyPoint3x4(points[triangles[i + 2]]))) chosen.Add(i);
				}
				if (chosen.Count == 0) continue;
				any = true;
				MeshCopier copier = new MeshCopier(mesh);
				GameObject piece = new GameObject("InteriorBuilder elevator piece") { layer = renderer.gameObject.layer };
				piece.transform.SetParent(platform, false);
				piece.transform.position = renderer.transform.position;
				piece.transform.rotation = renderer.transform.rotation;
				piece.transform.localScale = renderer.transform.lossyScale;
				piece.AddComponent<MeshFilter>().sharedMesh = copier.Take(chosen);
				piece.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
				room.Swap(filter, copier.Leave(chosen));
			}
			return any;
		}

		// What the top of the platform looks like from above
		static List<Vector2> OutlineOf(Transform platform, Transform root, Bounds plate)
		{
			List<Vector2> points = new List<Vector2>();
			plate.Expand(0.004f);
			foreach (MeshFilter filter in platform.GetComponentsInChildren<MeshFilter>(true))
			{
				Matrix4x4 matrix = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
				foreach (Vector3 vertex in filter.sharedMesh.vertices)
				{
					Vector3 at = matrix.MultiplyPoint3x4(vertex);
					if (plate.Contains(at)) points.Add(new Vector2(at.x, at.z));
				}
			}
			return Outlines.Hull(points);
		}

		static List<Vector2> Grow(List<Vector2> outline, float by) { return Outlines.Grow(outline, by); }

		// The floor it came out of is hollow: close the edges of the hole
		static void Rim(Room room, List<Vector2> outline, ConfigNode node)
		{
			float top = 0, bottom = 0;
			node.TryGetValue("floorTop", ref top);
			node.TryGetValue("floorBottom", ref bottom);
			Solid shape = new Solid();
			shape.Band(outline, bottom - 0.0015f, top + 0.0015f, true, 0); // a hair too tall, so that nothing shines through the corner
			GameObject rim = shape.Make("InteriorBuilder elevator rim", room.Root, Kerbals, Paints.Edge("dark"));
			rim.AddComponent<PieceTag>();
		}

		// FreeIva's floor is one box: swap it for four around the hole
		static void OpenFloor(Room room, Bounds plate)
		{
			foreach (BoxCollider floor in Tree.Under<BoxCollider>(room.Root))
			{
				if (floor.isTrigger || !floor.enabled || floor.gameObject.layer != Kerbals || Tree.Above<InternalProp>(floor.transform) != null || floor.name.StartsWith("InteriorBuilder", StringComparison.Ordinal)) continue;
				Bounds bounds = WallPatch.Transformed(new Bounds(floor.center, floor.size), room.Root.worldToLocalMatrix * floor.transform.localToWorldMatrix);
				if (bounds.size.y > 0.2f || !bounds.Intersects(plate)) continue;
				floor.enabled = false;
				Vector3 low = bounds.min, high = bounds.max;
				Side(room, new Vector3(low.x, low.y, low.z), new Vector3(high.x, high.y, plate.min.z));
				Side(room, new Vector3(low.x, low.y, plate.max.z), new Vector3(high.x, high.y, high.z));
				Side(room, new Vector3(low.x, low.y, plate.min.z), new Vector3(plate.min.x, high.y, plate.max.z));
				Side(room, new Vector3(plate.max.x, low.y, plate.min.z), new Vector3(high.x, high.y, plate.max.z));
			}
		}

		static void Side(Room room, Vector3 low, Vector3 high)
		{
			if (high.x - low.x < 0.005f || high.z - low.z < 0.005f) return;
			GameObject side = new GameObject("InteriorBuilder floor") { layer = Kerbals };
			side.transform.SetParent(room.Root, false);
			BoxCollider box = side.AddComponent<BoxCollider>();
			box.center = (low + high) / 2;
			box.size = high - low;
		}

		// ---- riding ----

		public override void Toggle() { goal = goal > 0 ? 0 : depth; }
		public override string Hint { get { return "elevator " + (IsDown ? "up" : "down"); } }

		void FixedUpdate()
		{
			if (now == goal) return;
			float next = Mathf.MoveTowards(now, goal, Speed * Time.fixedDeltaTime);
			Bounds here = plate;
			here.center += Vector3.down * now;
			if (!Carry(here, now - next, 0.12f)) return;
			now = next;
			transform.localPosition = Vector3.down * now;
		}

		protected override bool IsNear(Vector3 at, Vector3 look)
		{
			if (!room.Bounds.Contains(at)) return false;
			if (new Vector2(at.x - plate.center.x, at.z - plate.center.z).magnitude < Reach) return true;
			foreach (Vector3 button in buttons) if ((button - at).magnitude < 1.2f && Vector3.Angle(button - at, look) < 20) return true;
			return false;
		}
	}

	// The control boxes on both decks can be clicked, too
	public class ElevatorButton : MonoBehaviour
	{
		public Ride Ride;

		void OnMouseDown() { if (Ride != null && Session.Current == null) Ride.Toggle(); }
	}
}
