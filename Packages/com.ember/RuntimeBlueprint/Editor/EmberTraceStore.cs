using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Ember.RuntimeBlueprint
{
    public readonly struct EmberFact
    {
        public readonly long Generation, Sequence, Request, Timestamp;
        public readonly int Frame;
        public readonly string Kind, Stage;
        public readonly EmberNode From, To;

        internal EmberFact(long generation, long sequence, string kind, string stage, EmberNode from, EmberNode to, long request)
        {
            Generation = generation;
            Sequence = sequence;
            Request = request;
            Timestamp = Stopwatch.GetTimestamp();
            Frame = Time.frameCount;
            Kind = kind;
            Stage = stage;
            From = from;
            To = to;
        }
    }

    // 单消费者，按序排空。缺口后重新建立基线，不跨缺口补画。
    internal sealed class EmberTraceStore
    {
        private readonly EmberFact[] _buffer;
        private long _written, _read;
        internal long Lost { get; private set; }
        internal int Pending => (int)(_written - _read);
        internal EmberTraceStore(int capacity) => _buffer = new EmberFact[capacity];

        internal void Write(long generation, string kind, string stage, EmberNode from, EmberNode to, long request)
        {
            if (Pending == _buffer.Length)
            {
                _read++;
                Lost++;
            }
            _buffer[_written % _buffer.Length] = new EmberFact(generation, _written + 1, kind, stage, from, to, request);
            _written++;
        }

        internal IReadOnlyList<EmberFact> Drain()
        {
            if (_written == _read) return Array.Empty<EmberFact>();
            var start = Stopwatch.GetTimestamp();
            var rows = new List<EmberFact>(Math.Min(256, Pending));
            do
            {
                var index = _read++ % _buffer.Length;
                rows.Add(_buffer[index]);
                _buffer[index] = default;
            } while (_read < _written && rows.Count < 256 && Stopwatch.GetTimestamp() - start < Stopwatch.Frequency / 2000);
            return rows.AsReadOnly();
        }
    }
}
