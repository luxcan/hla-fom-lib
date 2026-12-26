using System;
using System.Collections.Generic;
using System.Linq;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>Builds hand-made byte fixtures: integers and floats big-endian unless the method says LE.</summary>
internal sealed class OctetWriter {
    private readonly List<byte> _octets = new();

    public OctetWriter Octet(int value) {
        _octets.Add(checked((byte)value));
        return this;
    }

    public OctetWriter Octets(params byte[] values) {
        _octets.AddRange(values);
        return this;
    }

    public OctetWriter Zeros(int count) => Octets(new byte[count]);

    public OctetWriter Int16(short value) => BigEndian(BitConverter.GetBytes(value));

    public OctetWriter UInt16(ushort value) => BigEndian(BitConverter.GetBytes(value));

    public OctetWriter Int32(int value) => BigEndian(BitConverter.GetBytes(value));

    public OctetWriter UInt32(uint value) => BigEndian(BitConverter.GetBytes(value));

    public OctetWriter Float32(float value) => BigEndian(BitConverter.GetBytes(value));

    public OctetWriter Float64(double value) => BigEndian(BitConverter.GetBytes(value));

    public OctetWriter Int32Le(int value) => LittleEndian(BitConverter.GetBytes(value));

    public OctetWriter Float64Le(double value) => LittleEndian(BitConverter.GetBytes(value));

    /// <summary>Latin-1 text, one octet per character.</summary>
    public OctetWriter Latin1(string text) => Octets(text.Select(character => checked((byte)character)).ToArray());

    /// <summary>UTF-16 code units, big-endian.</summary>
    public OctetWriter Utf16(params char[] units) {
        foreach (var unit in units) {
            UInt16(unit);
        }

        return this;
    }

    public byte[] ToArray() => _octets.ToArray();

    private OctetWriter BigEndian(byte[] machineOrder) {
        if (BitConverter.IsLittleEndian) {
            Array.Reverse(machineOrder);
        }

        return Octets(machineOrder);
    }

    private OctetWriter LittleEndian(byte[] machineOrder) {
        if (!BitConverter.IsLittleEndian) {
            Array.Reverse(machineOrder);
        }

        return Octets(machineOrder);
    }
}
