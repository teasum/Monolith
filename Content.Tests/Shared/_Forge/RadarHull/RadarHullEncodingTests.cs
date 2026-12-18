using System;
using Content.Shared._Forge.RadarHull;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests.Shared._Forge.RadarHull;

[TestFixture]
[TestOf(typeof(RadarHullEncoding))]
public sealed class RadarHullEncodingTests
{
    [Test]
    public void PackingRoundTripPreservesKindDirAndActive()
    {
        foreach (RadarHullCellKind kind in Enum.GetValues(typeof(RadarHullCellKind)))
        {
            foreach (RadarHullDir dir in Enum.GetValues(typeof(RadarHullDir)))
            {
                for (var activeIdx = 0; activeIdx < 2; activeIdx++)
                {
                    var active = activeIdx == 1;
                    var packed = RadarHullCellPacking.Pack(kind, dir, active);

                    Assert.That(RadarHullCellPacking.GetKind(packed), Is.EqualTo(kind));
                    Assert.That(RadarHullCellPacking.GetDir(packed), Is.EqualTo(dir));
                    Assert.That(RadarHullCellPacking.IsActive(packed), Is.EqualTo(active));
                }
            }
        }
    }

    [Test]
    public void FromAngleMapsCardinalsCorrectly()
    {
        Assert.That(RadarHullCellPacking.FromAngle(Angle.Zero), Is.EqualTo(RadarHullDir.South));
        Assert.That(RadarHullCellPacking.FromAngle(Angle.FromDegrees(90)), Is.EqualTo(RadarHullDir.East));
        Assert.That(RadarHullCellPacking.FromAngle(Angle.FromDegrees(180)), Is.EqualTo(RadarHullDir.North));
        Assert.That(RadarHullCellPacking.FromAngle(Angle.FromDegrees(-90)), Is.EqualTo(RadarHullDir.West));
    }

    [Test]
    public void EncodeDecodeEmptyAndSingle()
    {
        var emptyEncoded = RadarHullEncoding.Encode(ReadOnlySpan<byte>.Empty);
        Assert.That(emptyEncoded, Is.Empty);
        Assert.That(RadarHullEncoding.Decode(emptyEncoded, 0), Is.Empty);

        var single = new[] { RadarHullCellPacking.Pack(RadarHullCellKind.Reactor, active: true) };
        var singleEncoded = RadarHullEncoding.Encode(single);
        var singleDecoded = RadarHullEncoding.Decode(singleEncoded, 1);
        Assert.That(singleDecoded, Is.EqualTo(single));
    }

    [Test]
    public void EncodeDecodeLongRunsExceeding255()
    {
        var source = new byte[640];
        var deck = RadarHullCellPacking.Pack(RadarHullCellKind.Deck);
        var bulkhead = RadarHullCellPacking.Pack(RadarHullCellKind.Bulkhead);

        Array.Fill(source, deck, 0, 600);
        for (var i = 600; i < 640; i++)
        {
            source[i] = i % 2 == 0 ? bulkhead : deck;
        }

        var encoded = RadarHullEncoding.Encode(source);
        Assert.That(encoded.Length, Is.LessThan(source.Length));

        var decoded = RadarHullEncoding.Decode(encoded, source.Length);
        Assert.That(decoded, Is.EqualTo(source));
    }

    [Test]
    public void DecodeHandlesTruncatedStreamSafely()
    {
        var malformed = new byte[] { 5, 3, 9 }; // trailing odd byte ignored
        var decoded = RadarHullEncoding.Decode(malformed, 6);

        Assert.That(decoded, Is.EqualTo(new byte[] { 5, 5, 5, 0, 0, 0 }));
    }
}
