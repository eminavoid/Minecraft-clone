using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// Fills a chunk column using Mathf.PerlinNoise.
/// Not Burst-compiled so terrain stays identical to the previous generator.
/// Still runs on the Unity Job worker threads.
/// After filling the terrain, decorates the chunk with deterministic trees.
/// </summary>
public struct GenerateChunkJob : IJob
{
    public int ChunkCoordX;
    public int ChunkCoordZ;
    public int Seed;
    public float NoiseScale;
    public int BaseTerrainHeight;
    public int TerrainAmplitude;
    public int DirtLayerDepth;
    public byte AirID;
    public byte GrassID;
    public byte DirtID;
    public byte StoneID;

    // Tree settings. TreeDensity is "one candidate every N columns" (0 disables trees).
    public int TreeDensity;
    public int MinTrunkHeight;
    public int MaxTrunkHeight;
    public byte WoodID;
    public byte LeavesID;

    public NativeArray<byte> Blocks;

    public void Execute()
    {
        int chunkOffsetX = ChunkCoordX * Chunk.ChunkWidth;
        int chunkOffsetZ = ChunkCoordZ * Chunk.ChunkDepth;

        for (int x = 0; x < Chunk.ChunkWidth; x++)
        {
            for (int z = 0; z < Chunk.ChunkDepth; z++)
            {
                int terrainHeight = GetTerrainHeight(chunkOffsetX + x, chunkOffsetZ + z);

                for (int y = 0; y < Chunk.ChunkHeight; y++)
                {
                    byte blockId;
                    if (y > terrainHeight)
                        blockId = AirID;
                    else if (y == terrainHeight)
                        blockId = GrassID;
                    else if (y >= terrainHeight - DirtLayerDepth)
                        blockId = DirtID;
                    else
                        blockId = StoneID;

                    Blocks[Chunk.ToIndex(x, y, z)] = blockId;
                }
            }
        }

        DecorateWithTrees(chunkOffsetX, chunkOffsetZ);
    }

    /// <summary>
    /// Terrain height is a pure function of (globalX, globalZ, seed), so it can be
    /// evaluated for columns outside this chunk. That is what lets trees cross
    /// chunk borders without waiting for neighbor chunks to exist.
    /// </summary>
    private int GetTerrainHeight(int globalX, int globalZ)
    {
        float noiseCoordX = (globalX + Seed) * NoiseScale;
        float noiseCoordZ = (globalZ + Seed) * NoiseScale;
        float noiseValue = Mathf.PerlinNoise(noiseCoordX, noiseCoordZ);

        int terrainHeight = BaseTerrainHeight + Mathf.FloorToInt(noiseValue * TerrainAmplitude);
        if (terrainHeight >= Chunk.ChunkHeight)
            terrainHeight = Chunk.ChunkHeight - 1;

        return terrainHeight;
    }

    /// <summary>
    /// Scans tree anchors in a margin around the chunk (anchored trees whose canopy
    /// can reach into this chunk) and grows every tree that passes the placement
    /// tests. Each tree only writes blocks that fall inside this chunk.
    /// </summary>
    private void DecorateWithTrees(int chunkOffsetX, int chunkOffsetZ)
    {
        if (TreeDensity <= 0)
            return;

        int margin = TreeGenerator.CanopyMargin;
        for (int localX = -margin; localX < Chunk.ChunkWidth + margin; localX++)
        {
            for (int localZ = -margin; localZ < Chunk.ChunkDepth + margin; localZ++)
            {
                int globalX = chunkOffsetX + localX;
                int globalZ = chunkOffsetZ + localZ;

                if (!TreeGenerator.IsTreeAnchor(globalX, globalZ, Seed, TreeDensity))
                    continue;

                int groundY = GetTerrainHeight(globalX, globalZ);
                int trunkHeight = TreeGenerator.GetTrunkHeight(
                    globalX, globalZ, Seed, MinTrunkHeight, MaxTrunkHeight);

                // Leave headroom for the canopy top layer.
                if (groundY + trunkHeight + 2 >= Chunk.ChunkHeight)
                    continue;

                TreeGenerator.TryGrowTree(
                    globalX, globalZ, groundY, trunkHeight,
                    AirID, WoodID, LeavesID, Blocks);
            }
        }
    }
}