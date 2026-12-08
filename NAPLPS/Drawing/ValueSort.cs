// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Numerics;

namespace NAPLPS.Drawing;

/// <summary>
/// Sorts of plain number arrays, written without generics.
///
/// The rasterizers sort a few numbers for every row of every shape. On iOS the runtime compiles
/// code ahead of time, and it has no compiled form of Array.Sort for a given number type: each
/// comparison then goes through a slow shared path. Measured on an iPad, that was 45 % of the
/// time to draw a page of polygons. These sorts are compiled as they stand on every platform.
/// </summary>
internal static class ValueSort
{
    // Array.IntrosortSizeThreshold in the .NET runtime.
    private const int InsertionLimit = 16;

    /// <summary>
    /// Sorts the first <paramref name="count"/> values. A sort of plain values has one result,
    /// whatever the algorithm, so this is the result of Array.Sort(values, 0, count).
    /// </summary>
    public static void Floats(float[] values, int count)
    {
        if (count > 48)
        {
            Array.Sort(values, 0, count);
            return;
        }

        // NaN sorts before every number, as it does in Array.Sort.
        for (int i = 1; i < count; i++)
        {
            float value = values[i];
            int j = i - 1;

            while (j >= 0 && Before(value, values[j]))
            {
                values[j + 1] = values[j];
                j--;
            }

            values[j + 1] = value;
        }
    }

    private static bool Before(float a, float b)
    {
        return a < b || (float.IsNaN(a) && !float.IsNaN(b));
    }

    /// <summary>
    /// Sorts <paramref name="keys"/> and moves <paramref name="items"/> with them. The result is
    /// that of Array.Sort(keys, items), also in the order of items whose keys are equal: this is
    /// the algorithm of the .NET runtime for comparable keys (GenericArraySortHelper), step for
    /// step. A test compares the two.
    /// </summary>
    public static void FloatsWithItems(float[] keys, int[] items)
    {
        int length = keys.Length;

        if (length <= 1)
        {
            return;
        }

        // The pre-pass of the runtime: all NaN keys go to the front, and the rest is sorted.
        int nan = 0;

        for (int i = 0; i < length; i++)
        {
            if (float.IsNaN(keys[i]))
            {
                (keys[nan], keys[i]) = (keys[i], keys[nan]);
                (items[nan], items[i]) = (items[i], items[nan]);
                nan++;
            }
        }

        if (nan == length)
        {
            return;
        }

        int rest = length - nan;

        IntroSort(keys, items, nan, rest, 2 * (BitOperations.Log2((uint)rest) + 1));
    }

    private static void SwapIfGreater(float[] keys, int[] items, int i, int j)
    {
        if (keys[i] > keys[j])
        {
            (keys[i], keys[j]) = (keys[j], keys[i]);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    private static void Swap(float[] keys, int[] items, int i, int j)
    {
        (keys[i], keys[j]) = (keys[j], keys[i]);
        (items[i], items[j]) = (items[j], items[i]);
    }

    // The part [start, start + partitionSize) of the arrays.
    private static void IntroSort(float[] keys, int[] items, int start, int partitionSize, int depthLimit)
    {
        while (partitionSize > 1)
        {
            if (partitionSize <= InsertionLimit)
            {
                if (partitionSize == 2)
                {
                    SwapIfGreater(keys, items, start, start + 1);
                    return;
                }

                if (partitionSize == 3)
                {
                    SwapIfGreater(keys, items, start, start + 1);
                    SwapIfGreater(keys, items, start, start + 2);
                    SwapIfGreater(keys, items, start + 1, start + 2);
                    return;
                }

                InsertionSort(keys, items, start, partitionSize);
                return;
            }

            if (depthLimit == 0)
            {
                HeapSort(keys, items, start, partitionSize);
                return;
            }

            depthLimit--;

            int p = PickPivotAndPartition(keys, items, start, partitionSize);

            // The part after the pivot, then the part before it.
            IntroSort(keys, items, start + p + 1, partitionSize - (p + 1), depthLimit);
            partitionSize = p;
        }
    }

    // Returns the place of the pivot, counted from start.
    private static int PickPivotAndPartition(float[] keys, int[] items, int start, int length)
    {
        int hi = length - 1;
        int middle = hi >> 1;

        // Median of three: sort the first, the middle and the last key, and take the middle.
        SwapIfGreater(keys, items, start, start + middle);
        SwapIfGreater(keys, items, start, start + hi);
        SwapIfGreater(keys, items, start + middle, start + hi);

        float pivot = keys[start + middle];
        Swap(keys, items, start + middle, start + hi - 1);

        int left = 0;
        int right = hi - 1;

        while (left < right)
        {
            while (pivot > keys[start + ++left])
            {
            }

            while (pivot < keys[start + --right])
            {
            }

            if (left >= right)
            {
                break;
            }

            Swap(keys, items, start + left, start + right);
        }

        if (left != hi - 1)
        {
            Swap(keys, items, start + left, start + hi - 1);
        }

        return left;
    }

    private static void HeapSort(float[] keys, int[] items, int start, int n)
    {
        for (int i = n >> 1; i >= 1; i--)
        {
            DownHeap(keys, items, start, i, n);
        }

        for (int i = n; i > 1; i--)
        {
            Swap(keys, items, start, start + i - 1);
            DownHeap(keys, items, start, 1, i - 1);
        }
    }

    private static void DownHeap(float[] keys, int[] items, int start, int i, int n)
    {
        float d = keys[start + i - 1];
        int dItem = items[start + i - 1];

        while (i <= n >> 1)
        {
            int child = 2 * i;

            if (child < n && keys[start + child - 1] < keys[start + child])
            {
                child++;
            }

            if (!(d < keys[start + child - 1]))
            {
                break;
            }

            keys[start + i - 1] = keys[start + child - 1];
            items[start + i - 1] = items[start + child - 1];
            i = child;
        }

        keys[start + i - 1] = d;
        items[start + i - 1] = dItem;
    }

    private static void InsertionSort(float[] keys, int[] items, int start, int length)
    {
        for (int i = 0; i < length - 1; i++)
        {
            float t = keys[start + i + 1];
            int tItem = items[start + i + 1];
            int j = i;

            while (j >= 0 && t < keys[start + j])
            {
                keys[start + j + 1] = keys[start + j];
                items[start + j + 1] = items[start + j];
                j--;
            }

            keys[start + j + 1] = t;
            items[start + j + 1] = tItem;
        }
    }
}
