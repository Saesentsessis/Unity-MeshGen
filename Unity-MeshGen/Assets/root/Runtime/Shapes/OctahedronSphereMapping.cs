namespace Saesentsessis.MeshGeneration.Shapes
{
	/// <summary>
	/// How the vertices of a subdivided octahedron are moved onto the sphere by
	/// <see cref="MeshGenerator.CreateOctahedronSphereMesh"/>. Both keep the octahedron's six corners and place the
	/// edges' vertices on great circles; they differ inside the faces.
	/// </summary>
	public enum OctahedronSphereMapping : byte
	{
		/// <summary>
		/// Each face's barycentric coordinates are warped by a cubic that matches <c>sin(x * pi / 2)</c> at both ends
		/// (value and slope), then normalized. The most even edge lengths (the longest edge is about 1.45 times the
		/// shortest at any resolution), with a few multiplies and one reciprocal square root per vertex.
		/// </summary>
		CubicWarp = 0,

		/// <summary>
		/// Clarberg's equal-area octahedral mapping: every triangle covers the same area of the sphere. Triangle areas
		/// are the most even and the flat faces lie slightly closer to the sphere at high resolutions, but edge lengths
		/// vary more (up to about 1.75 times). Costs a square root, a sine and a cosine per vertex.
		/// </summary>
		EqualArea = 1
	}
}
