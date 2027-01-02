using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	public class Seat
	{
		public Transform Point; // where the kerbal sits
		public InternalSeat Live; // only in flight
		public int StockIndex = -1;

		public ProtoCrewMember Kerbal { get { return Live != null && Live.taken ? Live.crew : null; } }
	}

	// Where something is, and whether it's there at all. Undo works by putting these back.
	public struct Pose
	{
		public bool Gone;
		public Vector3 Position;
		public Quaternion Rotation;
		public float Scale;
	}

	// One thing in a cabin the player can pick up
	public class Item
	{
		public Room Room;
		public string Id; // what a saved layout calls it, for things the cabin came with
		public string Source; // how to make another one
		public bool IsStock;
		public Transform Body;
		public List<Transform> Extras = new List<Transform>(); // belts and the like, which go along
		public List<Seat> Seats = new List<Seat>();
		public Pose Home;
		public bool Gone;
		public float Scale = 1;
		public Bounds Bounds; // in the body's own space
		public string Label;
		public SitSpot Sit; // for placed seats
		public Device Device; // for things that work
		public List<Collider> Grips; // where you could hold on to it before it was moved, if it's a ladder

		Vector3 baseScale;
		bool claimed;

		public void Settle()
		{
			baseScale = Body.localScale;
			Home = Now;
		}

		public Pose Now
		{
			get
			{
				return new Pose
				{
					Gone = Gone,
					Position = Room.Root.InverseTransformPoint(Body.position),
					Rotation = Quaternion.Inverse(Room.Root.rotation) * Body.rotation,
					Scale = Scale
				};
			}
		}

		public bool HasMoved
		{
			get
			{
				Pose now = Now;
				return (now.Position - Home.Position).sqrMagnitude > 1e-8f || Quaternion.Angle(now.Rotation, Home.Rotation) > 0.05f || Mathf.Abs(now.Scale - Home.Scale) > 1e-4f;
			}
		}

		public void Put(Pose pose)
		{
			Claim();
			Body.position = Room.Root.TransformPoint(pose.Position);
			Body.rotation = Room.Root.rotation * pose.Rotation;
			Scale = pose.Scale;
			Body.localScale = baseScale * Scale;
			Gone = pose.Gone;
			if (Body.gameObject.activeSelf == Gone) Body.gameObject.SetActive(!Gone);
			if (!IsStock) return;
			Ladders.Follow(this);
			Room.Bumpers.Changed();
		}

		// From now on belts and sitting spots move with the body
		public void Claim()
		{
			if (claimed) return;
			claimed = true;
			foreach (Transform extra in Extras) if (extra != null) extra.SetParent(Body, true);
			foreach (Seat seat in Seats)
			{
				if (seat.Point != null && !seat.Point.IsChildOf(Body) && !Body.IsChildOf(seat.Point)) seat.Point.SetParent(Body, true);
			}
		}

		public void AddExtra(Transform extra)
		{
			Extras.Add(extra);
			if (claimed) extra.SetParent(Body, true);
		}

		public ProtoCrewMember Kerbal
		{
			get
			{
				foreach (Seat seat in Seats) if (seat.Kerbal != null) return seat.Kerbal;
				return null;
			}
		}

		public void Equip(Device device)
		{
			Device = device;
			if (!device.IsBuilt && !Lamp.IsSwitch(device)) Body.gameObject.AddComponent<Site>().Device = device;
		}

		public Vector3 Center { get { return Body.TransformPoint(Bounds.center); } }

		// A box around everything visible, in the space of "around"
		public static bool Measure(Transform around, IEnumerable<Transform> bodies, out Bounds bounds)
		{
			bounds = new Bounds();
			bool any = false;
			foreach (Transform body in bodies)
			{
				foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>(true))
				{
					Mesh mesh = MeshOf(renderer);
					if (mesh == null || !renderer.enabled || Room.IsMask(renderer) || renderer.transform is RectTransform) continue; // (no text on screens)
					Matrix4x4 matrix = around.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
					Bounds own = mesh.bounds;
					for (int i = 0; i < 8; ++i)
					{
						Vector3 corner = matrix.MultiplyPoint3x4(own.center + Vector3.Scale(own.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
						if (!any) { bounds = new Bounds(corner, Vector3.zero); any = true; } else bounds.Encapsulate(corner);
					}
				}
			}
			return any;
		}

		public static Mesh MeshOf(Renderer renderer)
		{
			SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
			if (skinned != null) return skinned.sharedMesh;
			MeshFilter filter = renderer.GetComponent<MeshFilter>();
			return filter == null ? null : filter.sharedMesh;
		}
	}
}
