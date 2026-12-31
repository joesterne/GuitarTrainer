using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GuitarAR.Takes
{
    /// <summary>
    /// Both hands over time, exactly as the headset reported them. Joints are kept relative to the wrist in
    /// steps of 0.05 mm, which takes about 50 KB a second. Reading works out the pose between two frames.
    /// </summary>
    public sealed class HandTrack
    {
        const int BlockFrames = 512, Hands = 2, JointNumbers = 7, HandNumbers = (HandJoints.Count - 1) * JointNumbers;
        const float PositionSteps = 20000f, FurthestJoint = 1.6f;
        const double ShortestGap = 1.0 / 100.0;    // Keeps every frame up to 90 a second.
        const double LongestBridge = 0.25;         // Across a longer gap, the hand waits instead of floating over.
        const int Tracked = 1, Sure = 2, FirstFinger = 4;
        const int Magic = 0x48524147, Version = 1; // "GARH"

        /// <summary>Fixed blocks, so that a growing recording never has to be copied while the player plays.</summary>
        sealed class Block
        {
            public readonly double[] Times = new double[BlockFrames];
            public readonly byte[] Flags = new byte[BlockFrames * Hands];
            public readonly Pose[] Wrists = new Pose[BlockFrames * Hands];
            public readonly short[] Joints = new short[BlockFrames * Hands * HandNumbers];
        }

        readonly List<Block> _blocks = new List<Block>();

        public int Count { get; private set; }

        /// <summary>
        /// The middle of where the player's hands were, facing the way the player faced. Reading moves the
        /// hands from here to wherever they should appear, because rooms and seats change between takes.
        /// </summary>
        public Pose Home = Pose.identity;

        public double TimeAt(int index) => _blocks[index / BlockFrames].Times[index % BlockFrames];

        public void Add(HandFrame left, HandFrame right, double time)
        {
            if (Count > 0 && time - TimeAt(Count - 1) < ShortestGap) return;
            Block block = Next(time, out int slot);
            Pack(left, block, slot * Hands);
            Pack(right, block, slot * Hands + 1);
        }

        /// <summary>Fills in a hand as it was at a time, moved to <paramref name="home"/>. Leaves its Time alone.</summary>
        public void Read(Side side, double time, Pose home, HandFrame into)
        {
            into.Side = side;
            into.IsTracked = into.IsHighConfidence = false;
            Array.Clear(into.FingerHighConfidence, 0, HandJoints.FingerCount);
            if (Count == 0) return;

            int a = Mathf.Max(0, LastAtOrBefore(time)), b = Mathf.Min(a + 1, Count - 1);
            Block from = _blocks[a / BlockFrames], to = _blocks[b / BlockFrames];
            int i = a % BlockFrames * Hands + (int)side, j = b % BlockFrames * Hands + (int)side;
            double gap = TimeAt(b) - TimeAt(a);
            float t = gap > 0 && gap <= LongestBridge && (from.Flags[i] & to.Flags[j] & Tracked) != 0
                ? Mathf.Clamp01((float)((time - TimeAt(a)) / gap)) : 0f;

            int flags = from.Flags[i];
            into.IsTracked = (flags & Tracked) != 0;
            into.IsHighConfidence = (flags & Sure) != 0;
            for (int f = 0; f < HandJoints.FingerCount; f++) into.FingerHighConfidence[f] = (flags & (FirstFinger << f)) != 0;
            // The last known pose stays, as it does with a live hand.
            if (!into.IsTracked) return;

            Quaternion turn = home.rotation * Quaternion.Inverse(Home.rotation);
            Vector3 position = home.position + turn * (Vector3.Lerp(from.Wrists[i].position, to.Wrists[j].position, t) - Home.position);
            Quaternion rotation = turn * Quaternion.Slerp(from.Wrists[i].rotation, to.Wrists[j].rotation, t);
            int m = i * HandNumbers, n = j * HandNumbers;
            for (int joint = 0; joint < HandJoints.Count; joint++)
            {
                if (joint == (int)HandJoint.Wrist)
                {
                    into.Joints[joint] = new Pose(position, rotation);
                    continue;
                }
                Pose p = Unpack(from.Joints, m), q = Unpack(to.Joints, n);
                into.Joints[joint] = new Pose(position + rotation * Vector3.Lerp(p.position, q.position, t),
                    rotation * Quaternion.Slerp(p.rotation, q.rotation, t));
                m += JointNumbers;
                n += JointNumbers;
            }
        }

        /// <summary>A copy of the frames between two times, with <paramref name="shift"/> added to their times.</summary>
        public HandTrack Slice(double start, double end, double shift)
        {
            var part = new HandTrack { Home = Home };
            for (int i = Mathf.Max(0, LastAtOrBefore(start)); i < Count && TimeAt(i) <= end; i++)
            {
                Block source = _blocks[i / BlockFrames];
                int from = i % BlockFrames;
                Block block = part.Next(TimeAt(i) + shift, out int slot);
                Array.Copy(source.Flags, from * Hands, block.Flags, slot * Hands, Hands);
                Array.Copy(source.Wrists, from * Hands, block.Wrists, slot * Hands, Hands);
                Array.Copy(source.Joints, from * Hands * HandNumbers, block.Joints, slot * Hands * HandNumbers, Hands * HandNumbers);
            }
            return part;
        }

        int LastAtOrBefore(double time)
        {
            int low = 0, high = Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (TimeAt(middle) <= time) low = middle + 1;
                else high = middle;
            }
            return low - 1;
        }

        Block Next(double time, out int slot)
        {
            if (Count == _blocks.Count * BlockFrames) _blocks.Add(new Block());
            Block block = _blocks[Count / BlockFrames];
            slot = Count % BlockFrames;
            block.Times[slot] = time;
            Count++;
            return block;
        }

        static void Pack(HandFrame hand, Block block, int index)
        {
            int flags = (hand.IsTracked ? Tracked : 0) | (hand.IsHighConfidence ? Sure : 0);
            for (int f = 0; f < HandJoints.FingerCount; f++) if (hand.FingerHighConfidence[f]) flags |= FirstFinger << f;
            block.Flags[index] = (byte)flags;

            Pose wrist = hand[HandJoint.Wrist];
            wrist.rotation = Quaternion.Normalize(wrist.rotation);
            block.Wrists[index] = wrist;
            Quaternion toWrist = Quaternion.Inverse(wrist.rotation);
            int at = index * HandNumbers;
            for (int joint = 0; joint < HandJoints.Count; joint++)
            {
                if (joint == (int)HandJoint.Wrist) continue;
                Vector3 p = toWrist * (hand.Joints[joint].position - wrist.position);
                Quaternion r = Quaternion.Normalize(toWrist * hand.Joints[joint].rotation);
                for (int axis = 0; axis < 3; axis++)
                    block.Joints[at++] = (short)Mathf.RoundToInt(Mathf.Clamp(p[axis], -FurthestJoint, FurthestJoint) * PositionSteps);
                for (int part = 0; part < 4; part++)
                    block.Joints[at++] = (short)Mathf.RoundToInt(Mathf.Clamp(r[part], -1f, 1f) * short.MaxValue);
            }
        }

        static Pose Unpack(short[] numbers, int at) => new Pose(
            new Vector3(numbers[at], numbers[at + 1], numbers[at + 2]) / PositionSteps,
            Quaternion.Normalize(new Quaternion(numbers[at + 3], numbers[at + 4], numbers[at + 5], numbers[at + 6])));

        // ---- File ----

        internal void Write(BinaryWriter file)
        {
            file.Write(Magic);
            file.Write(Version);
            file.Write(Count);
            Write(file, Home);
            var bytes = new byte[Hands * HandNumbers * 2];
            for (int i = 0; i < Count; i++)
            {
                Block block = _blocks[i / BlockFrames];
                int slot = i % BlockFrames;
                file.Write((float)block.Times[slot]);
                for (int hand = slot * Hands; hand < (slot + 1) * Hands; hand++)
                {
                    file.Write(block.Flags[hand]);
                    Write(file, block.Wrists[hand]);
                }
                Buffer.BlockCopy(block.Joints, slot * bytes.Length, bytes, 0, bytes.Length);
                file.Write(bytes);
            }
        }

        internal static HandTrack Read(BinaryReader file)
        {
            if (file.ReadInt32() != Magic) throw new InvalidDataException("This isn't a hand recording.");
            int version = file.ReadInt32();
            if (version != Version) throw new InvalidDataException($"Hand recordings of version {version} aren't supported.");
            int count = file.ReadInt32();
            var track = new HandTrack { Home = ReadPose(file) };
            var bytes = new byte[Hands * HandNumbers * 2];
            double last = double.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                double time = file.ReadSingle();
                if (!(time >= last)) throw new InvalidDataException("The hand recording is damaged.");
                last = time;
                Block block = track.Next(time, out int slot);
                for (int hand = slot * Hands; hand < (slot + 1) * Hands; hand++)
                {
                    block.Flags[hand] = file.ReadByte();
                    block.Wrists[hand] = ReadPose(file);
                }
                if (file.Read(bytes, 0, bytes.Length) != bytes.Length) throw new EndOfStreamException("The hand recording is cut short.");
                Buffer.BlockCopy(bytes, 0, block.Joints, slot * bytes.Length, bytes.Length);
            }
            return track;
        }

        static void Write(BinaryWriter file, Pose pose)
        {
            for (int i = 0; i < 3; i++) file.Write(pose.position[i]);
            for (int i = 0; i < 4; i++) file.Write(pose.rotation[i]);
        }

        static Pose ReadPose(BinaryReader file) => new Pose(
            new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle()),
            new Quaternion(file.ReadSingle(), file.ReadSingle(), file.ReadSingle(), file.ReadSingle()));
    }
}
