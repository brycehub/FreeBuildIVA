using System.Collections.Generic;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA
{
	// The doors in the habitation dome slide into the wall, there's hardly room to swing them. FreeIva (and the builder) still plays the
	// animation of a door that swings; this looks how far it got and puts the door where a sliding one would be by then.
	class SlidingDoor : MonoBehaviour
	{
		// in the space of a Station Parts cabin door
		const float Way = 0.46f, Edge = 0.236f; // how far it goes, and where the wall begins
		const float Swung = 125; // degrees, when it's as good as open

		class Piece
		{
			public MeshFilter Filter;
			public Mesh Whole, Cut;
		}

		readonly List<Piece> pieces = new List<Piece>();
		Transform door;
		Vector3 place;
		Quaternion shut, last;
		float now;

		public static void Add(FreeIvaHatch hatch)
		{
			Transform door = Doorway.DoorOf(hatch);
			if (door == null || !hatch.HasAnimation && hatch.GetComponentInChildren<Animation>(true) == null || hatch.GetComponent<SlidingDoor>() != null) return;
			SlidingDoor slide = hatch.gameObject.AddComponent<SlidingDoor>();
			slide.door = door;
			slide.place = door.localPosition;
			slide.shut = slide.last = door.localRotation;
			// no handle: there are buttons next to it (see DoorButtons.cs)
			foreach (Transform part in door.GetComponentsInChildren<Transform>(true)) if (part.name == "handle") part.gameObject.SetActive(false);
			foreach (MeshFilter filter in door.GetComponentsInChildren<MeshFilter>(false))
			{
				if (filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
				slide.pieces.Add(new Piece { Filter = filter, Whole = filter.sharedMesh = Bare(filter.sharedMesh) });
				BareDoor.Paint(filter.GetComponent<Renderer>());
			}
			// the other halves of the hinges are on the frame
			foreach (MeshFilter filter in hatch.GetComponentsInChildren<MeshFilter>(true))
			{
				if (!filter.name.StartsWith("CabinDoorRing") || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
				filter.sharedMesh = Bare(filter.sharedMesh);
				BareDoor.Paint(filter.GetComponent<Renderer>());
			}
		}

		static readonly Dictionary<Mesh, Mesh> smooth = new Dictionary<Mesh, Mesh>();

		// Only the panel, or the frame: the hinges and the two little knobs of the handle are separate pieces
		static Mesh Bare(Mesh mesh)
		{
			Mesh rest;
			if (smooth.TryGetValue(mesh, out rest) && rest != null) return rest;
			if (smooth.ContainsValue(mesh)) return mesh;
			Vector3[] points = mesh.vertices;
			HashSet<Vector3Int> extras = new HashSet<Vector3Int>();
			foreach (List<int> piece in Domes.Loose(points, Builder.Pieces.AllTriangles(mesh)))
			{
				Bounds box = new Bounds(points[piece[0]], Vector3.zero);
				foreach (int corner in piece) box.Encapsulate(points[corner]);
				if (Mathf.Max(box.size.x, Mathf.Max(box.size.y, box.size.z)) > 0.3f) continue;
				for (int i = 0; i + 2 < piece.Count; i += 3) extras.Add(new Vector3Int(piece[i], piece[i + 1], piece[i + 2]));
			}
			return smooth[mesh] = extras.Count == 0 ? mesh : Domes.Without(mesh, extras);
		}

		// after the animation had its turn
		void LateUpdate()
		{
			if (door == null) return;
			Quaternion found = door.localRotation;
			if (found.x == last.x && found.y == last.y && found.z == last.z && found.w == last.w) return; // nothing moved it
			float goal = Mathf.Clamp01(Quaternion.Angle(shut, found) / Swung);
			if (goal < 0.004f) goal = 0;
			// a touch off when it isn't shut, to tell this from what the animation does
			door.localRotation = goal > 0 ? shut * Quaternion.Euler(0, 0.05f, 0) : shut;
			last = door.localRotation;
			door.localPosition = place + Domes.Within(door.parent, transform).inverse.MultiplyVector(new Vector3(0, 0, Way * goal));
			if (goal == now) return;
			now = goal;
			foreach (Piece piece in pieces) Show(piece);
		}

		// What's in the wall doesn't show
		void Show(Piece piece)
		{
			if (piece.Filter == null) return;
			Mesh old = piece.Cut;
			piece.Cut = now == 0 ? null : Domes.Cut(piece.Whole, Domes.Within(piece.Filter.transform, transform), new List<List<Plane>> { new List<Plane> { new Plane(Vector3.back, Edge) } }, false);
			piece.Filter.sharedMesh = piece.Cut ?? piece.Whole;
			if (old != null) Destroy(old);
		}

		void OnDestroy() { foreach (Piece piece in pieces) if (piece.Cut != null) Destroy(piece.Cut); }
	}
}
