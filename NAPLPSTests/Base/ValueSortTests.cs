// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Reflection;

namespace NAPLPSTests.Base;

/// <summary>
/// The rasterizers sort with their own code (NAPLPS.Drawing.ValueSort), because Array.Sort of a
/// number type goes through a slow shared path on platforms that compile ahead of time. The keyed
/// sort must give the result of Array.Sort(keys, items) exactly, also in the order of items with
/// equal keys, because that sort is not stable and the rasterizer was written against its order.
/// </summary>
[TestClass]
public class ValueSortTests
{
    private static readonly Type Sorts = typeof(NAPLPS.Drawing.DrawContext).Assembly.GetType("NAPLPS.Drawing.ValueSort", throwOnError: true)!;

    private static readonly MethodInfo FloatsWithItems = Sorts.GetMethod("FloatsWithItems", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

    private static readonly MethodInfo Floats = Sorts.GetMethod("Floats", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

    /// <summary>Keys with many equal values, and now and then a NaN, an infinity or a signed zero.</summary>
    private static float[] Keys(Random random, int length, int distinct)
    {
        var keys = new float[length];

        for (int i = 0; i < length; i++)
        {
            int pick = random.Next(100);

            keys[i] = pick switch
            {
                0 => float.NaN,
                1 => float.PositiveInfinity,
                2 => float.NegativeInfinity,
                3 => -0f,
                4 => 0f,
                _ => (random.Next(distinct) - distinct / 2) * 0.25f,
            };
        }

        return keys;
    }

    [TestMethod]
    public void KeyedSortGivesTheResultOfArraySort()
    {
        var random = new Random(20261206);

        for (int round = 0; round < 4000; round++)
        {
            // Lengths on both sides of the limits of the algorithm: 16 for the insertion sort,
            // and long arrays with few distinct keys, which reach the heap sort.
            int length = round % 7 == 0 ? random.Next(200, 3000) : random.Next(0, 70);
            int distinct = round % 3 == 0 ? 3 : random.Next(1, 400);
            var keys = Keys(random, length, distinct);
            var items = Enumerable.Range(0, length).ToArray();

            var expectedKeys = (float[])keys.Clone();
            var expectedItems = (int[])items.Clone();
            Array.Sort(expectedKeys, expectedItems);

            FloatsWithItems.Invoke(null, [keys, items]);

            CollectionAssert.AreEqual(expectedItems, items, $"round {round}: items, length {length}, {distinct} distinct keys");
            Assert.IsTrue(expectedKeys.AsSpan().SequenceEqual(keys) || SameBits(expectedKeys, keys), $"round {round}: keys");
        }
    }

    [TestMethod]
    public void KeyedSortGivesTheResultOfArraySortOnOrderedInput()
    {
        // Rising, falling and constant keys: the inputs that drive a quicksort to its depth limit.
        foreach (int length in new[] { 2, 3, 16, 17, 33, 500, 5000 })
        {
            foreach (int shape in new[] { 0, 1, 2, 3 })
            {
                var keys = new float[length];

                for (int i = 0; i < length; i++)
                {
                    keys[i] = shape switch
                    {
                        0 => i,
                        1 => length - i,
                        2 => 7f,
                        _ => i % 2 == 0 ? i : length - i,
                    };
                }

                var items = Enumerable.Range(0, length).ToArray();
                var expectedKeys = (float[])keys.Clone();
                var expectedItems = (int[])items.Clone();
                Array.Sort(expectedKeys, expectedItems);

                FloatsWithItems.Invoke(null, [keys, items]);

                CollectionAssert.AreEqual(expectedItems, items, $"length {length}, shape {shape}");
            }
        }
    }

    [TestMethod]
    public void PlainSortGivesTheResultOfArraySort()
    {
        var random = new Random(7);

        for (int round = 0; round < 3000; round++)
        {
            int length = random.Next(0, 120);
            int count = random.Next(0, length + 1);
            var values = Keys(random, length, random.Next(1, 60));
            var expected = (float[])values.Clone();
            Array.Sort(expected, 0, count);

            Floats.Invoke(null, [values, count]);

            // Equal values have no order of their own, so the numbers are compared, not the bits:
            // a zero and a negative zero can change places.
            for (int i = 0; i < length; i++)
            {
                Assert.IsTrue(expected[i].Equals(values[i]) || (expected[i] == 0f && values[i] == 0f), $"round {round}, index {i}: {values[i]} against {expected[i]}");
            }
        }
    }

    private static bool SameBits(float[] a, float[] b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (BitConverter.SingleToInt32Bits(a[i]) != BitConverter.SingleToInt32Bits(b[i]))
            {
                return false;
            }
        }

        return true;
    }
}
