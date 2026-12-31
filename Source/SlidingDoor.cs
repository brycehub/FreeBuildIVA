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
		const float Way = 0.46f, Edge = 0.236f, HandleEdge = 0.21f; // how far it goes, and where the wall begins for the door and for its handle
		const float Swung = 125; // degrees, when it's as good as open

		class Piece
		{
			public MeshFilter Filter;
			public Mesh Whole, Cut;
			public bool IsHandle;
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
			foreach (MeshFilter filter in door.GetComponentsInChildren<MeshFilter>(true))
				if (filter.sharedMesh != null && filter.sharedMesh.isReadable) slide.pieces.Add(new Piece { Filter = filter, Whole = filter.sharedMesh, IsHandle = filter.name == "handle" });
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
			piece.Cut = now == 0 ? null : Domes.Cut(piece.Whole, Domes.Within(piece.Filter.transform, transform), new List<List<Plane>> { new List<Plane> { new Plane(Vector3.back, piece.IsHandle ? HandleEdge : Edge) } }, false);
			piece.Filter.sharedMesh = piece.Cut ?? piece.Whole;
			if (old != null) Destroy(old);
		}

		void OnDestroy() { foreach (Piece piece in pieces) if (piece.Cut != null) Destroy(piece.Cut); }
	}
}
