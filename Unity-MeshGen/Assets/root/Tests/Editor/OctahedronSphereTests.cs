using System;
using System.Linq;
using NUnit.Framework;
using Saesentsessis.MeshGeneration.Shapes;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Saesentsessis.MeshGeneration.Tests.Editor
{
	public class OctahedronSphereTests
	{
		private static readonly int[] Resolutions = { 0, 1, 2, 3, 7, 20 };

		private static readonly OctahedronSphereMapping[] Mappings =
			{ OctahedronSphereMapping.CubicWarp, OctahedronSphereMapping.EqualArea };

		// ---------- Descriptor ----------

		[TestCase(0, 6, 8)]
		[TestCase(1, 18, 32)]
		[TestCase(3, 66, 128)]
		[TestCase(7, 258, 512)]
		public void Descriptor_CountsVerticesAndTriangles(int resolution, int vertices, int triangles)
		{
			var descriptor = MeshGenerator.CreateOctahedronSphereMeshDescriptor(resolution, OctahedronSphereMapping.CubicWarp);

			Assert.AreEqual(resolution + 1, descriptor.SegmentsPerEdge);
			Assert.AreEqual(vertices, descriptor.VertexCount);
			Assert.AreEqual(triangles * 3, descriptor.IndexCount);
		}

		[Test]
		public void Descriptor_RejectsResolutionsOutsideTheRange_AndUnknownMappings()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() =>
				MeshGenerator.CreateOctahedronSphereMeshDescriptor(-1, OctahedronSphereMapping.CubicWarp));
			Assert.Throws<ArgumentOutOfRangeException>(() =>
				MeshGenerator.CreateOctahedronSphereMeshDescriptor(MeshGenerator.MaxOctahedronSphereResolution + 1,
					OctahedronSphereMapping.CubicWarp));
			Assert.Throws<ArgumentOutOfRangeException>(() =>
				MeshGenerator.CreateOctahedronSphereMeshDescriptor(1, (OctahedronSphereMapping)7));

			var largest = MeshGenerator.CreateOctahedronSphereMeshDescriptor(MeshGenerator.MaxOctahedronSphereResolution,
				OctahedronSphereMapping.EqualArea);
			Assert.Greater(largest.IndexCount, 0, "The largest resolution's index count fits an int.");
		}

		// ---------- Mesh ----------

		[Test]
		public void Mesh_IsAClosedUnitSphere_WithConsistentOutwardWinding(
			[ValueSource(nameof(Resolutions))] int resolution, [ValueSource(nameof(Mappings))] OctahedronSphereMapping mapping)
		{
			var descriptor = MeshGenerator.CreateOctahedronSphereMeshDescriptor(resolution, mapping);
			var mesh = MeshGenerator.CreateOctahedronSphereMesh(descriptor);

			try
			{
				var vertices = MeshAssert.Vertices(mesh);
				var indices = mesh.triangles;

				Assert.AreEqual(descriptor.VertexCount, vertices.Length);
				Assert.AreEqual(descriptor.IndexCount, indices.Length);
				MeshAssert.IndicesInRange(indices, 0, descriptor.VertexCount);
				MeshAssert.NoDegenerateTriangles(vertices, indices, 1e-7f);
				MeshAssert.Closed(indices);
				MeshAssert.ConsistentWinding(indices);
				MeshAssert.FacesOutwards(vertices, indices);
				MeshAssert.OnUnitSphere(vertices, 1e-5f);
			}
			finally
			{
				Object.DestroyImmediate(mesh);
			}
		}

		[Test]
		public void Mesh_KeepsTheOctahedronCorners_PolesFirstAndLast(
			[ValueSource(nameof(Resolutions))] int resolution, [ValueSource(nameof(Mappings))] OctahedronSphereMapping mapping)
		{
			var descriptor = MeshGenerator.CreateOctahedronSphereMeshDescriptor(resolution, mapping);
			var mesh = MeshGenerator.CreateOctahedronSphereMesh(descriptor);

			try
			{
				var vertices = MeshAssert.Vertices(mesh);
				Assert.AreEqual(new float3(0f, 0f, 1f), vertices[0], "North pole");
				Assert.AreEqual(new float3(0f, 0f, -1f), vertices[^1], "South pole");

				foreach (var corner in new[] { new float3(1f, 0f, 0f), new float3(0f, 1f, 0f), new float3(-1f, 0f, 0f), new float3(0f, -1f, 0f) })
					Assert.IsTrue(vertices.Any(v => math.distance(v, corner) < 1e-5f), $"Corner {corner}");

				var equator = vertices.Count(v => math.abs(v.z) < 1e-6f);
				Assert.AreEqual(4 * descriptor.SegmentsPerEdge, equator, "Equator vertices");
			}
			finally
			{
				Object.DestroyImmediate(mesh);
			}
		}

		/// <summary>
		/// Regression limits from the comparison of spherize formulas (2026-11-30): the longest edge over the shortest,
		/// the largest flat triangle over the smallest, and the factor the mesh must be scaled by for its flat faces to
		/// enclose the unit sphere.
		/// </summary>
		[TestCase(OctahedronSphereMapping.CubicWarp, 3, 1.387f, 1.545f, 1.0479f)]
		[TestCase(OctahedronSphereMapping.CubicWarp, 7, 1.444f, 1.772f, 1.0132f)]
		[TestCase(OctahedronSphereMapping.EqualArea, 3, 1.646f, 1.795f, 1.0476f)]
		[TestCase(OctahedronSphereMapping.EqualArea, 7, 1.726f, 1.820f, 1.0120f)]
		public void Mesh_SpacesVerticesAsMeasured(OctahedronSphereMapping mapping, int resolution, float edgeSpread,
			float areaSpread, float inflation)
		{
			const float tolerance = 0.005f;
			var descriptor = MeshGenerator.CreateOctahedronSphereMeshDescriptor(resolution, mapping);
			var mesh = MeshGenerator.CreateOctahedronSphereMesh(descriptor);

			try
			{
				var vertices = MeshAssert.Vertices(mesh);
				var indices = mesh.triangles;
				float minEdge = float.MaxValue, maxEdge = 0f, minArea = float.MaxValue, maxArea = 0f, minPlane = float.MaxValue;

				for (var t = 0; t < indices.Length; t += 3)
				{
					var a = vertices[indices[t]];
					var b = vertices[indices[t + 1]];
					var c = vertices[indices[t + 2]];

					foreach (var edge in new[] { math.distance(a, b), math.distance(b, c), math.distance(c, a) })
					{
						minEdge = math.min(minEdge, edge);
						maxEdge = math.max(maxEdge, edge);
					}

					var normal = math.cross(b - a, c - a);
					var area = 0.5f * math.length(normal);
					minArea = math.min(minArea, area);
					maxArea = math.max(maxArea, area);
					minPlane = math.min(minPlane, math.dot(math.normalize(normal), a));
				}

				Assert.AreEqual(edgeSpread, maxEdge / minEdge, tolerance, "Edge spread");
				Assert.AreEqual(areaSpread, maxArea / minArea, tolerance, "Area spread");
				Assert.AreEqual(inflation, 1f / minPlane, tolerance, "Inflation");
			}
			finally
			{
				Object.DestroyImmediate(mesh);
			}
		}

		[TestCase(126, IndexFormat.UInt16)]
		[TestCase(127, IndexFormat.UInt32)]
		public void Mesh_UsesThirtyTwoBitIndicesOnlyWhenNeeded(int resolution, IndexFormat expected)
		{
			var descriptor = MeshGenerator.CreateOctahedronSphereMeshDescriptor(resolution, OctahedronSphereMapping.CubicWarp);
			var mesh = MeshGenerator.CreateOctahedronSphereMesh(descriptor);

			try
			{
				Assert.AreEqual(expected, mesh.indexFormat);
				MeshAssert.IndicesInRange(mesh.triangles, 0, descriptor.VertexCount);
				MeshAssert.Closed(mesh.triangles);
			}
			finally
			{
				Object.DestroyImmediate(mesh);
			}
		}

		[Test]
		public void Mesh_BoundsAreTheUnitSphere()
		{
			var descriptor = MeshGenerator.CreateOctahedronSphereMeshDescriptor(4, OctahedronSphereMapping.EqualArea);
			var mesh = MeshGenerator.CreateOctahedronSphereMesh(descriptor);

			try
			{
				Assert.AreEqual(new Bounds(Vector3.zero, new Vector3(2f, 2f, 2f)), mesh.bounds);
				Assert.AreEqual(mesh.bounds, mesh.GetSubMesh(0).bounds);
			}
			finally
			{
				Object.DestroyImmediate(mesh);
			}
		}

		[Test]
		public void GenerateMesh_Extension_MatchesCreateOctahedronSphereMesh()
		{
			var descriptor = MeshGenerator.CreateOctahedronSphereMeshDescriptor(5, OctahedronSphereMapping.CubicWarp);
			var created = MeshGenerator.CreateOctahedronSphereMesh(descriptor);
			var extension = descriptor.GenerateMesh();

			try
			{
				CollectionAssert.AreEqual(created.vertices, extension.vertices);
				CollectionAssert.AreEqual(created.triangles, extension.triangles);
			}
			finally
			{
				Object.DestroyImmediate(created);
				Object.DestroyImmediate(extension);
			}
		}

		// ---------- Raw data ----------

		[Test]
		public void GenerateData_AllOverloadsWriteTheSameMesh_ShiftedByTheBaseVertexIndex(
			[Values(0, 2, 7)] int resolution, [ValueSource(nameof(Mappings))] OctahedronSphereMapping mapping,
			[Values(0, 7)] int baseVertex)
		{
			var descriptor = MeshGenerator.CreateOctahedronSphereMeshDescriptor(resolution, mapping);
			var mesh = MeshGenerator.CreateOctahedronSphereMesh(descriptor);

			try
			{
				var expectedVertices = MeshAssert.Vertices(mesh);
				var expectedIndices = mesh.triangles.Select(i => i + baseVertex).ToArray();
				var vertexCount = descriptor.VertexCount;
				var indexCount = descriptor.IndexCount;

				using var ownVertices = new NativeArray<float3>(vertexCount, Allocator.Temp);
				using var sharedVertices = new NativeArray<float3>(baseVertex + vertexCount, Allocator.Temp);
				using var shortIndices = new NativeArray<ushort>(indexCount, Allocator.Temp);
				using var intIndices = new NativeArray<int>(indexCount, Allocator.Temp);
				var vertexSlice = new NativeSlice<float3>(sharedVertices, baseVertex, vertexCount);

				MeshGenerator.GenerateOctahedronSphereMeshData(descriptor, ownVertices, shortIndices, (ushort)baseVertex);
				Check("NativeArray<ushort>", ownVertices.ToArray(), shortIndices.Select(i => (int)i).ToArray());

				MeshGenerator.GenerateOctahedronSphereMeshData(descriptor, ownVertices, intIndices, baseVertex);
				Check("NativeArray<int>", ownVertices.ToArray(), intIndices.ToArray());

				MeshGenerator.GenerateOctahedronSphereMeshData(descriptor, vertexSlice, new NativeSlice<ushort>(shortIndices),
					(ushort)baseVertex);
				Check("NativeSlice<ushort>", vertexSlice.ToArray(), shortIndices.Select(i => (int)i).ToArray());

				MeshGenerator.GenerateOctahedronSphereMeshData(descriptor, vertexSlice, new NativeSlice<int>(intIndices), baseVertex);
				Check("NativeSlice<int>", vertexSlice.ToArray(), intIndices.ToArray());

				void Check(string name, float3[] vertices, int[] indices)
				{
					CollectionAssert.AreEqual(expectedVertices, vertices, $"{name}: vertices");
					CollectionAssert.AreEqual(expectedIndices, indices, $"{name}: indices");
				}
			}
			finally
			{
				Object.DestroyImmediate(mesh);
			}
		}
	}
}
