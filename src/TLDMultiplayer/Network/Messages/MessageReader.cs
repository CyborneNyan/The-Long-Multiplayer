using System;
using System.Text;
using UnityEngine;

namespace TLDMultiplayer.Network.Messages
{
    /// <summary>
    /// Liest eine empfangene Nachricht in derselben Reihenfolge, in der MessageWriter sie geschrieben hat.
    /// Ist die Nachricht zu kurz, wird eine MessageFormatException geworfen (der MessageRouter fängt sie ab).
    /// </summary>
    public sealed class MessageReader
    {
        private readonly byte[] _data;
        private int _pos;

        public MessageId Id { get; }

        /// <summary>Noch ungelesene Bytes.</summary>
        public int Remaining => _data.Length - _pos;

        public MessageReader(byte[] data)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            if (data.Length < 1) throw new MessageFormatException("Leere Nachricht");
            Id = (MessageId)data[0];
            _pos = 1;
        }

        public byte ReadByte() { Need(1); return _data[_pos++]; }
        public bool ReadBool() => ReadByte() != 0;
        public int ReadInt() { Need(4); int v = BitConverter.ToInt32(_data, _pos); _pos += 4; return v; }
        public uint ReadUInt() { Need(4); uint v = BitConverter.ToUInt32(_data, _pos); _pos += 4; return v; }
        public long ReadLong() { Need(8); long v = BitConverter.ToInt64(_data, _pos); _pos += 8; return v; }
        public ulong ReadULong() { Need(8); ulong v = BitConverter.ToUInt64(_data, _pos); _pos += 8; return v; }
        public float ReadFloat() { Need(4); float v = BitConverter.ToSingle(_data, _pos); _pos += 4; return v; }

        public string ReadString()
        {
            Need(2);
            int length = BitConverter.ToUInt16(_data, _pos);
            _pos += 2;
            Need(length);
            string v = Encoding.UTF8.GetString(_data, _pos, length);
            _pos += length;
            return v;
        }

        public Vector3 ReadVector3() => new Vector3(ReadFloat(), ReadFloat(), ReadFloat());

        public Quaternion ReadQuaternion() => new Quaternion(ReadFloat(), ReadFloat(), ReadFloat(), ReadFloat());

        private void Need(int count)
        {
            if (Remaining < count)
                throw new MessageFormatException($"Nachricht {Id} zu kurz (brauche {count} Bytes, habe {Remaining})");
        }
    }

    /// <summary>Fehler beim Lesen einer Nachricht (falscher Aufbau oder zu kurz).</summary>
    public sealed class MessageFormatException : Exception
    {
        public MessageFormatException(string message) : base(message) { }
    }
}
