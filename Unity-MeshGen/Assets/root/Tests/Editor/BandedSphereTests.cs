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
	public class BandedSphereTests
	{
		/// <summary>
		/// The half sphere's band layouts: every loop-bridging path, and odd rings (which the reflection turns by half a
		/// step).
		/// </summary>
		private static readonly int[][] BandLayouts =
		{
			new[] { 3 },
			new[] { 6, 6, 6 },
			new[] { 8, 4 },
			new[] { 4, 8 },
			new[] { 7, 5, 3 },
			new[] { 9, 7, 5, 3 },
			new[] { 5, 9, 4, 7, 3 },
			new[] { 100, 50, 25, 12, 6, 3 },
			new[] { 64, 32, 16, 8, 4 }
		};

		// ---------- Descriptor ----------

		[Test]
		public void Descriptor_FromBands_DoublesTheHalfSphere_SharingTheEquator()
		{
			using var descriptor = Descriptor(8, 6, 4);

			// Half sphere: 8 + 6 + 4 + 1 = 19 vertices, (14 + 10 + 4) triangles. The reflection adds all but the 8 equator
			// vertices and every triangle.
			Assert.AreEqual(2 * 19 - 8, descriptor.VertexCount);
			Assert.AreEqual(2 * (14 + 10 + 4) * 3, descriptor.IndexCount);
			Assert.AreEqual(8, descriptor.Resolution);
			CollectionAssert.AreEqual(new[] { 8, 6, 4 }, descriptor.BandVertexCounts.ToArray());
		}

		[Test]
		public void Descriptor_FromBands_RejectsWhatTheHalfSphereRejects()
		{
			foreach (var bands in new[] { new[] { 2 }, new[] { 8, 2 } })
			{
				using var counts = new NativeArray<int>(bands, Allocator.Temp);
				Assert.Throws<ArgumentOutOfRangeException>(() => MeshGenerator.CreateBandedSphereMeshDescriptor(counts),
					$"Bands {string.Join(", ", bands)}");
			}

			using var empty = new NativeArray<int>(0, Allocator.Temp);
			Assert.Throws<ArgumentException>(() => MeshGenerator.CreateBandedSphereMeshDescriptor(empty));
		}

		[TestCase(3)]
		[TestCase(6)]
		[TestCase(16)]
		[TestCase(100)]
		public void Descriptor_FromResolution_UsesTheHalfSphereBands(int resolution)
		{
			using var descriptor = MeshGenerator.CreateBandedSphereMeshDescriptor(resolution, Allocator.Temp);
			using var halfSphere = MeshGenerator.CreateHollowHalfSphereMeshDescriptor(resolution, Allocator.Temp);

			CollectionAssert.AreEqual(halfSphere.BandVertexCounts.ToArray(), descriptor.BandVertexCounts.ToArray());
			Assert.AreEqual(2 * halfSphere.VertexCount - halfSphere.Resolution, descriptor.VertexCount);
			Assert.AreEqual(2 * halfSphere.IndexCount, descriptor.IndexCount);
		}

		[Test]
		public void Descriptor_TakesOwnershipOfTheBands_UnlessCopied()
		{
			var owned = new NativeArray<int>(new[] { 8, 4 }, Allocator.Persistent);
			var descriptor = MeshGenerator.CreateBandedSphereMeshDescriptor(owned);
			descriptor.Dispose();
			Assert.Catch(() => _ = owned[0], "Disposing the descriptor disposes the array it was given.");

			using var kept = new NativeArray<int>(new[] { 8, 4 }, Allocator.Persistent);
			var copy = MeshGenerator.CreateBandedSphereMeshDescriptorWithCopy(kept, Allocator.Persistent);
			copy.Dispose();
			Assert.AreEqual(8, kept[0], "The copying overload leaves the caller's array alone.");
		}

		[Test]
		public void Descriptor_WithoutChecks_CountsLikeTheCheckedOne()
		{
			using var counts = new NativeArray<int>(new[] { 100, 50, 25, 12, 6, 3 }, Allocator.Temp);
			using var copy = new NativeArray<int>(counts, Allocator.Temp);

			MeshGenerator.CreateBandedSphereMeshDescriptor(counts, out var fast);
			var safe = MeshGenerator.CreateBandedSphereMeshDescriptor(copy);

			Assert.AreEqual(safe.VertexCount, fast.VertexCount);
			Assert.AreEqual(safe.IndexCount, fast.IndexCount);
		}

		// ---------- Mesh ----------

		[Test]
		public void Mesh_UpperHalfIsTheHalfSphere_LowerHalfItsReflection([ValueSource(nameof(BandLayouts))] int[] bands)
		{
			using var descriptor = Descriptor(bands);
			using var halfDescriptor = HalfSphereDescriptor(bands);
			var mesh = MeshGenerator.CreateBandedSphereMesh(descriptor);
			var halfMesh = MeshGenerator.CreateHollowHalfSphereMesh(halfDescriptor);

			try
			{
				var vertices = MeshAssert.Vertices(mesh);
				var halfVertices = MeshAssert.Vertices(halfMesh);
				var indices = mesh.triangles;
				var halfIndices = halfMesh.triangles;

				Assert.AreEqual(descriptor.VertexCount, vertices.Length);
				CollectionAssert.AreEqual(halfVertices, vertices.Take(halfVertices.Length).ToArray(), "Upper half vertices");
				CollectionAssert.AreEqual(halfIndices, indices.Take(halfIndices.Length).ToArray(), "Upper half indices");

				// Lower ring b is upper ring b reflected through the centre, in the same order from some start vertex:
				// n / 2 for an even ring (its upper ring's own angles).
				var upperFirst = bands[0];
				var lowerFirst = halfVertices.Length;
				for (var band = 1; band < bands.Length; band++)
				{
					var count = bands[band];
					var start = Enumerable.Range(0, count).FirstOrDefault(k =>
						math.distance(vertices[lowerFirst], -halfVertices[upperFirst + k]) < 1e-6f);

					for (var j = 0; j < count; j++)
					{
						var upper = halfVertices[upperFirst + (j + start) % count];
						Assert.AreEqual(-upper, vertices[lowerFirst + j], $"Band {band}, lower vertex {j} (start {start})");
					}

					if (count % 2 == 0)
						Assert.AreEqual(count / 2, start, $"Band {band}: an even ring starts at its vertex n / 2.");

					upperFirst += count;
					lowerFirst += count;
				}

				Assert.AreEqual(new float3(0f, 0f, -1f), vertices[^1], "The lower apex is the last vertex.");
			}
			finally
			{
				Object.DestroyImmediate(mesh);
				Object.DestroyImmediate(halfMesh);
			}
		}

		[Test]
		public void Mesh_OppositeViewsMatch_ForEvenEquators([ValueSource(nameof(BandLayouts))] int[] bands)
		{
			// With an even equator every vertex has its reflection through the centre in the mesh. (An odd equator
			// ring has no opposite vertices: only the other rings are reflected there.)
			if (bands[0] % 2 != 0)
				Assert.Ignore("Odd equator.");

			using var descriptor = Descriptor(bands);
			var mesh = MeshGenerator.CreateBandedSphereMesh(descriptor);

			try
			{
				var vertices = MeshAssert.Vertices(mesh);
				foreach (var vertex in vertices)
					Assert.IsTrue(vertices.Any(v => math.distance(v, -vertex) < 1e-5f), $"{vertex} has no opposite vertex.");
			}
			finally
			{
				Object.DestroyImmediate(mesh);
			}
		}

		[Test]
		public void Mesh_IsClosed_WithConsistentOutwardWinding([ValueSource(nameof(BandLayouts))] int[] bands)
		{
			using var descriptor = Descriptor(bands);
			var mesh = MeshGenerator.CreateBandedSphereMesh(descriptor);

			try
			{
				var vertices = MeshAssert.Vertices(mesh);
				var indices = mesh.triangles;

				Assert.AreEqual(descriptor.IndexCount, indices.Length);
				MeshAssert.IndicesInRange(indices, 0, descriptor.VertexCount);
				MeshAssert.NoDegenerateTriangles(vertices, indices, 1e-6f);
				MeshAssert.Closed(indices);
				MeshAssert.ConsistentWinding(indices);
				MeshAssert.FacesOutwards(vertices, indices);
				MeshAssert.OnUnitSphere(vertices, 1e-4f);
			}
			finally
			{
				Object.DestroyImmediate(mesh);
			}
		}

		[Test]
		public void Mesh_BoundsAreTheUnitSphere()
		{
			using var descriptor = Descriptor(16, 8, 4);
			var mesh = MeshGenerator.CreateBandedSphereMesh(descriptor);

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

		[TestCase(100, IndexFormat.UInt16)]
		[TestCase(70000, IndexFormat.UInt32)]
		public void Mesh_UsesThirtyTwoBitIndicesOnlyWhenNeeded(int ringVertices, IndexFormat expected)
		{
			using var descriptor = Descriptor(ringVertices);
			var mesh = MeshGenerator.CreateBandedSphereMesh(descriptor);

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
		public void GenerateMesh_Extension_MatchesCreateBandedSphereMesh()
		{
			var descriptor = Descriptor(12, 6, 3);
			var created = MeshGenerator.CreateBandedSphereMesh(descriptor);
			var extension = descriptor.GenerateMesh();

			try
			{
				CollectionAssert.AreEqual(created.vertices, extension.vertices);
				CollectionAssert.AreEqual(created.triangles, extension.triangles);
			}
			finally
			{
				descriptor.Dispose();
				Object.DestroyImmediate(created);
				Object.DestroyImmediate(extension);
			}
		}

		// ---------- Raw data ----------

		[Test]
		public void GenerateData_AllOverloadsWriteTheSameMesh_ShiftedByTheBaseVertexIndex(
			[ValueSource(nameof(BandLayouts))] int[] bands, [Values(0, 7)] int baseVertex)
		{
			using var descriptor = Descriptor(bands);
			var mesh = MeshGenerator.CreateBandedSphereMesh(descriptor);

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

				MeshGenerator.GenerateBandedSphereMeshData(descriptor, ownVertices, shortIndices, (ushort)baseVertex);
				Check("NativeArray<ushort>", ownVertices.ToArray(), shortIndices.Select(i => (int)i).ToArray());

				MeshGenerator.GenerateBandedSphereMeshData(descriptor, ownVertices, intIndices, baseVertex);
				Check("NativeArray<int>", ownVertices.ToArray(), intIndices.ToArray());

				MeshGenerator.GenerateBandedSphereMeshData(descriptor, vertexSlice, new NativeSlice<ushort>(shortIndices),
					(ushort)baseVertex);
				Check("NativeSlice<ushort>", vertexSlice.ToArray(), shortIndices.Select(i => (int)i).ToArray());

				MeshGenerator.GenerateBandedSphereMeshData(descriptor, vertexSlice, new NativeSlice<int>(intIndices), baseVertex);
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

		// ---------- Helpers ----------

		/// <summary>
		/// A descriptor that owns a copy of <paramref name="bands"/> (dispose it).
		/// </summary>
		private static BandedSphereMeshDescriptor Descriptor(params int[] bands)
		{
			var counts = new NativeArray<int>(bands, Allocator.Persistent);
			return MeshGenerator.CreateBandedSphereMeshDescriptor(counts);
		}

		private static HollowHalfSphereMeshDescriptor HalfSphereDescriptor(params int[] bands)
		{
			var counts = new NativeArray<int>(bands, Allocator.Persistent);
			return MeshGenerator.CreateHollowHalfSphereMeshDescriptor(counts);
		}
	}
}
