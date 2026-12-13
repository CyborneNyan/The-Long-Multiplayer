using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace TLDMultiplayer.Network.Messages
{
    /// <summary>
    /// Baut eine Nachricht als Bytes auf: zuerst die MessageId, dann die Werte in fester Reihenfolge.
    /// Gegenstück: MessageReader (gleiche Reihenfolge lesen). Zahlen in Little-Endian.
    /// </summary>
    public sealed class MessageWriter
    {
        private readonly MemoryStream _stream = new MemoryStream();
        private readonly BinaryWriter _writer;

        public MessageId Id { get; }

        public MessageWriter(MessageId id)
        {
            Id = id;
            _writer = new BinaryWriter(_stream, Encoding.UTF8);
            _writer.Write((byte)id);
        }

        public MessageWriter WriteByte(byte value) { _writer.Write(value); return this; }
        public MessageWriter WriteBool(bool value) { _writer.Write(value); return this; }
        public MessageWriter WriteInt(int value) { _writer.Write(value); return this; }
        public MessageWriter WriteUInt(uint value) { _writer.Write(value); return this; }
        public MessageWriter WriteLong(long value) { _writer.Write(value); return this; }
        public MessageWriter WriteULong(ulong value) { _writer.Write(value); return this; }
        public MessageWriter WriteFloat(float value) { _writer.Write(value); return this; }

        /// <summary>Text als UTF-8 mit vorangestellter Länge (ushort, max. 65535 Bytes).</summary>
        public MessageWriter WriteString(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            if (bytes.Length > ushort.MaxValue) throw new ArgumentException("Text zu lang für eine Nachricht");
            _writer.Write((ushort)bytes.Length);
            _writer.Write(bytes);
            return this;
        }

        public MessageWriter WriteVector3(Vector3 value)
        {
            _writer.Write(value.x);
            _writer.Write(value.y);
            _writer.Write(value.z);
            return this;
        }

        public MessageWriter WriteQuaternion(Quaternion value)
        {
            _writer.Write(value.x);
            _writer.Write(value.y);
            _writer.Write(value.z);
            _writer.Write(value.w);
            return this;
        }

        /// <summary>Fertige Nachricht als Bytes.</summary>
        public byte[] ToArray()
        {
            _writer.Flush();
            return _stream.ToArray();
        }
    }
}
