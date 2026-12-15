// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;

namespace ShiftAtMidnight.AvatarMod.Models
{
    public static class ModelChecks
    {
        public static readonly BoneSlot[] Required = {
            BoneSlot.Hips, BoneSlot.Spine, BoneSlot.Head,
            BoneSlot.LeftArm, BoneSlot.LeftForeArm, BoneSlot.LeftHand,
            BoneSlot.RightArm, BoneSlot.RightForeArm, BoneSlot.RightHand,
            BoneSlot.LeftUpLeg, BoneSlot.LeftLeg, BoneSlot.LeftFoot,
            BoneSlot.RightUpLeg, BoneSlot.RightLeg, BoneSlot.RightFoot
        };

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }

        private static void Finite(float[] values, long length)
        {
            Check(values.Length == length, "Invalid channel size");
            foreach (var x in values)
                Check(!float.IsNaN(x) && !float.IsInfinity(x), "Non-finite value");
        }

        // Model IDs are opaque lookup keys, never file paths or addresses.
        public static bool IsModelId(string id)
        {
            if (id == null || id.Length < 3 || id.Length > 96) return false;
            bool hasDot = false;
            char previous = '.';
            foreach (char c in id)
            {
                if (c == '.')
                {
                    if (previous == '.' || previous == '-') return false;
                    hasDot = true;
                }
                else if (c == '-')
                {
                    if (previous == '.') return false;
                }
                else if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9')) return false;
                previous = c;
            }
            return hasDot && previous != '.' && previous != '-';
        }

        public static void ValidateDetails(Details info)
        {
            Check(IsModelId(info.Id), "Use a model ID such as studio.name with lowercase letters, digits, dots and internal hyphens (up to 96 characters).");
            Check(!string.IsNullOrWhiteSpace(info.Name), "Model name is required");
            Check(info.Draws > 0 && info.Triangles > 0, "No visible triangles");
        }

        public static void Validate(Model model)
        {
            ValidateDetails(model.Info);
            ValidateRig(model.Nodes);
            ValidateMeshes(model);
        }

        public static void ValidateRig(Part[] nodes)
        {
            var seen = new HashSet<BoneSlot>();
            for (int i = 0; i < nodes.Length; i++)
            {
                var p = nodes[i];
                Check(i == 0 ? p.Parent == -1 : p.Parent >= 0 && p.Parent < i, "Invalid hierarchy");
                Check(p.BoneSlot <= BoneSlot.UpperChest && (p.BoneSlot == BoneSlot.None || seen.Add(p.BoneSlot)), "Invalid or repeated BoneSlot");
                Finite(p.Pose, 10);
                float norm = 0;
                for (int j = 3; j < 7; j++) norm += p.Pose[j] * p.Pose[j];
                Check(Math.Abs(norm - 1) < 0.002f, "Invalid rotation");
                for (int j = 7; j < 10; j++) Check(p.Pose[j] != 0, "Zero scale");
            }
            foreach (var BoneSlot in Required) Check(seen.Contains(BoneSlot), "Missing BoneSlot " + BoneSlot);
        }

        private static void ValidateMeshes(Model model)
        {
            foreach (var m in model.Maps)
            {
                Check(m.Width > 0 && m.Height > 0 && m.Encoded.Length > 0, "Invalid texture");
            }
            foreach (var m in model.Materials)
            {
                Check(m.Texture >= -1 && m.Texture < model.Maps.Length, "Invalid material");
                Check(m.Mode <= SurfaceMode.Transparent && m.Cutoff >= 0 && m.Cutoff <= 1, "Invalid alpha");
                Finite(m.Color, 4);
                Finite(m.TilingOffset, 4);
            }
            long triangles = 0, draws = 0;
            foreach (var group in model.Groups)
            {
                int n = group.Vertices.Length / 3;
                Check(n > 0 && group.Node >= 0 && group.Node < model.Nodes.Length, "Invalid mesh node");
                Finite(group.Vertices, n * 3L);
                Finite(group.Normals, n * 3L);
                Finite(group.UV, n * 2L);
                Finite(group.InverseBind, group.Bones.Length * 16L);
                foreach (int b in group.Bones) Check(b >= 0 && b < model.Nodes.Length, "Bad skin index");
                Check(group.Counts.Length == (group.Bones.Length == 0 ? 0 : n), "Invalid per-vertex counts");
                int k = 0;
                foreach (byte c in group.Counts)
                {
                    Check(c != 0 && c <= group.Weights.Length - k, "Missing vertex weights");
                    float sum = 0;
                    for (int j = 0; j < c; j++)
                    {
                        var x = group.Weights[k++];
                        Check(x.Index >= 0 && x.Index < group.Bones.Length && x.Weight >= 0 && x.Weight <= 1,
                            "Invalid skin influence");
                        sum += x.Weight;
                    }
                    Check(Math.Abs(sum - 1) < 0.01f, "Non-normalized skin weights");
                }
                Check(k == group.Weights.Length, "Unexpected skin influences");
                Check(group.Sections.Length > 0, "Mesh has no draw calls");
                foreach (var section in group.Sections)
                {
                    Check(section.Material >= 0 && section.Material < model.Materials.Length, "Missing material");
                    Check(section.Triangles.Length % 3 == 0, "Invalid triangle count");
                    foreach (int idx in section.Triangles) Check(idx >= 0 && idx < n, "Vertex out of range");
                    triangles += section.Triangles.Length / 3;
                    draws++;
                }
            }
            Check(triangles == model.Info.Triangles && draws == model.Info.Draws, "Model stats do not match geometry");
        }
    }
}
