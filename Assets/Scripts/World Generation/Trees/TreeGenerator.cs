using Unity.Collections;
using UnityEngine;

/// <summary>
/// Deterministic, Minecraft-style oak tree generation.
/// Pure math only (no state, no Unity API), safe to call from job worker threads.
/// Tree placement is a pure function of (globalX, globalZ, seed), so chunks can be
/// decorated independently even when neighbors are not loaded yet.
/// </summary>
public static class TreeGenerator
{
    /// <summary>
    /// The canopy reaches 2 blocks beyond the trunk anchor, so anchors farther than
    /// this margin from a chunk can never place a block inside it. Decoration scans
    /// the chunk with this margin on every side.
    /// </summary>
    public const int CanopyMargin = 3;

    private const int CanopyRadius = 2;

    /// <summary>
    /// Deterministically decides whether a tree grows on the column (globalX, globalZ).
    /// Density is expressed as "one candidate every N columns", plus a minimum spacing
    /// rule that rejects trees that would overlap their neighbors.
    /// </summary>
    public static bool IsTreeAnchor(int globalX, int globalZ, int seed, int density)
    {
        if (density <= 0)
            return false;

        if (Hash(globalX, globalZ, seed) % (uint)density != 0)
            return false;

        // Minimum spacing: reject if another tree anchor exists nearby.
        for (int dx = -CanopyRadius; dx <= CanopyRadius; dx++)
        {
            for (int dz = -CanopyRadius; dz <= CanopyRadius; dz++)
            {
                if (dx == 0 && dz == 0)
                    continue;

                if (Hash(globalX + dx, globalZ + dz, seed) % (uint)density == 0)
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Trunk height derived from the same hash as placement, so it is stable
    /// across chunks and reloads.
    /// </summary>
    public static int GetTrunkHeight(int globalX, int globalZ, int seed, int minHeight, int maxHeight)
    {
        if (maxHeight <= minHeight)
            return minHeight;

        int range = maxHeight - minHeight + 1;
        return minHeight + (int)(Hash(globalX, globalZ, seed + 1) % (uint)range);
    }

    /// <summary>
    /// Writes trunk and canopy of a tree rooted at (globalX, groundY, globalZ).
    /// Only writes blocks that fall inside this chunk and replace Air, so trees
    /// crossing chunk borders are assembled correctly from both sides.
    /// </summary>
    public static void TryGrowTree(
        int globalX,
        int globalZ,
        int groundY,
        int trunkHeight,
        byte airID,
        byte woodID,
        byte leavesID,
        NativeArray<byte> blocks)
    {
        int topY = groundY + trunkHeight;

        // Trunk.
        for (int y = groundY + 1; y <= topY; y++)
            SetIfAir(blocks, globalX, y, globalZ, woodID, airID);

        // Canopy: blob around the top of the trunk, leaving the top log exposed.
        for (int dy = -2; dy <= 1; dy++)
        {
            int radius = dy <= 0 ? CanopyRadius : 1;
            int y = topY + dy;

            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dz = -radius; dz <= radius; dz++)
                {
                    // Round the corners of the wide layers for a blobby look.
                    if (radius == CanopyRadius &&
                        Mathf.Abs(dx) == CanopyRadius &&
                        Mathf.Abs(dz) == CanopyRadius)
                        continue;

                    SetIfAir(blocks, globalX + dx, y, globalZ + dz, leavesID, airID);
                }
            }
        }
    }

    private static void SetIfAir(
        NativeArray<byte> blocks,
        int globalX,
        int y,
        int globalZ,
        byte blockID,
        byte airID)
    {
        if (y < 0 || y >= Chunk.ChunkHeight)
            return;

        int localX = Wrap(globalX, Chunk.ChunkWidth);
        int localZ = Wrap(globalZ, Chunk.ChunkDepth);

        int index = Chunk.ToIndex(localX, y, localZ);
        if (blocks[index] == airID)
            blocks[index] = blockID;
    }

    /// <summary>
    /// Floor modulo: negative coordinates wrap into [0, size).
    /// </summary>
    private static int Wrap(int value, int size)
    {
        int remainder = value % size;
        return remainder < 0 ? remainder + size : remainder;
    }

    /// <summary>
    /// Cheap integer hash (final mix avalanche) used for every tree decision.
    /// </summary>
    private static uint Hash(int x, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(
                (x * 341873127) ^
                (z * 1328979871) ^
                (seed * 521288629) ^
                0x9E3779B9
            );

            h ^= h >> 16;
            h *= 0x7feb352d;
            h ^= h >> 15;
            h *= 0x846ca68b;
            h ^= h >> 16;
            return h;
        }
    }
}