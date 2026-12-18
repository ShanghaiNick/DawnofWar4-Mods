using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using N = System.Numerics;

namespace Dow4Mods.Helsreach;

/// <summary>
/// The Reclusiarch's own gear. The game has no Chaplain on foot, and its bike Chaplain is one mesh that cannot be
/// taken apart, so the mod builds a crozius and a skull helm of its own (plain shapes made here in code, no game
/// art) and fixes them to a knight on foot: the knight's sword and shield are hidden while he carries them.
/// </summary>
internal static class Regalia
{
    /// <summary>The Reclusiarch's entity in the mission, or -1 when there is none.</summary>
    internal static int Entity = -1;

    private static Transform? _host;
    private static Vector3 _hostScale;
    private static readonly List<GameObject> Ours = new();
    private static readonly List<Renderer> Hidden = new();
    private static float _nextLook;
    private static int _dressed;
    private static bool _described;

    internal static void Reset()
    {
        Entity = -1;
        _dressed = 0;
        Undress();
    }

    /// <summary>Once a frame: keeps the gear on whichever model the game uses for the Reclusiarch.</summary>
    internal static void Frame()
    {
        if (Entity < 0 || !HelsreachPlugin.GrimaldusDress.Value)
        {
            return;
        }

        var now = Time.realtimeSinceStartup;
        if (now < _nextLook)
        {
            return;
        }

        _nextLook = now + 0.5f;
        try
        {
            var where = Garrison.WhereIs(Garrison.ReclusiarchGroupSuid, Entity);
            if (!where.HasValue)
            {
                // Fallen, or the mission is over: the model goes back to the game's pool as it was.
                Undress();
                return;
            }

            var spot = new Vector3(where.Value.X, 0f, -where.Value.Y);
            if (_host != null && _host.gameObject.activeInHierarchy && Flat(_host.position, spot) < 1.2f)
            {
                return;
            }

            Undress();
            var puppet = FindPuppet(spot);
            if (puppet != null)
            {
                Dress(puppet);
            }
        }
        catch (Exception e)
        {
            Entity = -1;
            Say($"stopped: {e.GetType().Name}: {e.Message}");
        }
    }

    private static float Flat(Vector3 a, Vector3 b)
    {
        var dx = a.x - b.x;
        var dz = a.z - b.z;
        return (float)Math.Sqrt(dx * dx + dz * dz);
    }

    private static Transform? FindPuppet(Vector3 spot)
    {
        var word = (HelsreachPlugin.GrimaldusModel.Value ?? string.Empty).Trim();
        Transform? best = null;
        var bestDistance = 1.5f;
        var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<SkinnedMeshRenderer>());
        for (var i = 0; i < all.Length; i++)
        {
            var one = all[i]?.TryCast<SkinnedMeshRenderer>();
            if (one == null || !one.gameObject.activeInHierarchy)
            {
                continue;
            }

            var root = one.transform.parent;
            if (root == null || (word.Length > 0 && !root.name.Contains(word, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var distance = Flat(root.position, spot);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = root;
            }
        }

        return best;
    }

    private static void Undress()
    {
        foreach (var one in Ours)
        {
            if (one != null)
            {
                UnityEngine.Object.Destroy(one);
            }
        }

        Ours.Clear();
        foreach (var one in Hidden)
        {
            if (one != null)
            {
                one.forceRenderingOff = false;
            }
        }

        Hidden.Clear();
        if (_host != null)
        {
            _host.localScale = _hostScale;
        }

        _host = null;
    }

    private static Transform? Find(Transform root, Func<string, bool> wanted, int depth = 0)
    {
        if (depth > 24)
        {
            return null;
        }

        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            if (wanted(child.name))
            {
                return child;
            }

            var deeper = Find(child, wanted, depth + 1);
            if (deeper != null)
            {
                return deeper;
            }
        }

        return null;
    }

    private static void Names(Transform at, string indent, System.Text.StringBuilder text, int depth = 0)
    {
        if (depth > 24)
        {
            return;
        }

        var p = at.localPosition;
        text.AppendLine($"{indent}{at.name}  local ({p.x:0.00}, {p.y:0.00}, {p.z:0.00})  scale {at.lossyScale.x:0.00}  shown {at.gameObject.activeInHierarchy}");
        for (var i = 0; i < at.childCount; i++)
        {
            Names(at.GetChild(i), indent + "  ", text, depth + 1);
        }
    }

    private static void HideUnder(Transform? at)
    {
        if (at == null)
        {
            return;
        }

        var list = at.GetComponentsInChildren<Renderer>(true);
        for (var i = 0; i < list.Length; i++)
        {
            var one = list[i];
            if (one != null && !Ours.Any(o => o != null && one.transform.IsChildOf(o.transform)))
            {
                one.forceRenderingOff = true;
                Hidden.Add(one);
            }
        }
    }

    private static void Dress(Transform host)
    {
        _host = host;
        _hostScale = host.localScale;
        var hand = Find(host, n => n.Equals("att_R_hand", StringComparison.OrdinalIgnoreCase));
        var offHand = Find(host, n => n.Equals("att_L_hand", StringComparison.OrdinalIgnoreCase));
        var head = Find(host, n => n.Contains("head", StringComparison.OrdinalIgnoreCase) && n.Contains("JNT", StringComparison.OrdinalIgnoreCase))
                   ?? Find(host, n => n.Contains("head", StringComparison.OrdinalIgnoreCase));
        var body = host.GetComponentInChildren<SkinnedMeshRenderer>(false);
        var height = body != null ? body.bounds.size.y : 0f;
        if (height < 0.5f || height > 30f)
        {
            height = 2.6f;
        }

        var layer = body != null ? body.gameObject.layer : host.gameObject.layer;
        if (!_described)
        {
            _described = true;
            try
            {
                var text = new System.Text.StringBuilder();
                text.AppendLine($"The Reclusiarch's host model, as the game builds it. Written by {HelsreachPlugin.Name} {HelsreachPlugin.Version}.");
                text.AppendLine($"height {height:0.00}; layer {layer}; body material(s): {Materials(body)}");
                Names(host, string.Empty, text);
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location) ?? ".", "reclusiarch_host.txt"), text.ToString());
            }
            catch
            {
                // A note for the builder only.
            }
        }

        // What the sword tells us: where the grip is and which way a weapon points in this hand.
        var grip = Vector3.zero;
        var along = Vector3.up;
        var length = height * 0.55f;
        Material? borrowed = null;
        if (hand != null)
        {
            var blade = hand.GetComponentInChildren<MeshFilter>(true);
            var mesh = blade != null ? blade.sharedMesh : null;
            if (blade != null && mesh != null)
            {
                var b = mesh.bounds;
                var size = b.size;
                var axis = size.x >= size.y && size.x >= size.z ? new Vector3(1f, 0f, 0f) : size.y >= size.z ? new Vector3(0f, 1f, 0f) : new Vector3(0f, 0f, 1f);
                var half = Math.Max(size.x, Math.Max(size.y, size.z)) * 0.5f;
                var endA = hand.InverseTransformPoint(blade.transform.TransformPoint(b.center - axis * half));
                var endB = hand.InverseTransformPoint(blade.transform.TransformPoint(b.center + axis * half));
                var nearA = endA.sqrMagnitude <= endB.sqrMagnitude;
                var from = nearA ? endA : endB;
                var to = nearA ? endB : endA;
                var span = to - from;
                if (span.magnitude > 0.01f)
                {
                    length = span.magnitude;
                    along = span / length;
                    grip = from;
                }

                var renderer = blade.GetComponent<MeshRenderer>();
                borrowed = renderer != null ? renderer.sharedMaterial : null;
            }
        }

        var lit = Shader.Find("HDRP/Lit");
        Material Paint(Color colour, float metal, float smooth)
        {
            Material made;
            if (lit != null)
            {
                made = new Material(lit);
            }
            else if (borrowed != null)
            {
                made = new Material(borrowed);
            }
            else
            {
                made = new Material(body!.sharedMaterial);
            }

            made.name = "Dow4Mods_Regalia";
            made.SetColor("_BaseColor", colour);
            made.SetColor("_Color", colour);
            made.SetFloat("_Metallic", metal);
            made.SetFloat("_Smoothness", smooth);
            return made;
        }

        var bone = Paint(new Color(0.86f, 0.82f, 0.68f), 0f, 0.35f);
        var gold = Paint(new Color(0.78f, 0.58f, 0.18f), 0.9f, 0.7f);
        var iron = Paint(new Color(0.10f, 0.10f, 0.11f), 0.8f, 0.5f);
        var pit = Paint(new Color(0.01f, 0.01f, 0.01f), 0f, 0.1f);

        GameObject Part(string name, Transform parent, Shape shape, Material paint)
        {
            var made = new GameObject(name);
            made.layer = layer;
            made.transform.SetParent(parent, false);
            made.AddComponent<MeshFilter>().sharedMesh = shape.Build(name);
            var renderer = made.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = paint;
            Ours.Add(made);
            return made;
        }

        var parts = new List<string>();
        if (hand != null)
        {
            HideUnder(hand);
            var staff = new GameObject("Dow4Mods_Crozius");
            staff.layer = layer;
            staff.transform.SetParent(hand, false);
            staff.transform.localPosition = grip;
            staff.transform.localRotation = Quaternion.FromToRotation(new Vector3(0f, 1f, 0f), along);
            var reach = length * HelsreachPlugin.GrimaldusCroziusLength.Value;
            staff.transform.localScale = new Vector3(reach, reach, reach);
            Ours.Add(staff);

            // Built one unit long along +Y, the grip at 0.
            var shaft = new Shape();
            shaft.Cylinder(0.020f, -0.16f, 0.80f, 10);
            Part("Dow4Mods_Crozius_Shaft", staff.transform, shaft, iron);

            var headPiece = new Shape();
            headPiece.Ball(new N.Vector3(0f, -0.18f, 0f), new N.Vector3(0.040f, 0.040f, 0.040f), 8, 6);
            headPiece.Cylinder(0.034f, 0.74f, 0.80f, 10);
            headPiece.Ball(new N.Vector3(0f, 0.87f, 0f), new N.Vector3(0.075f, 0.075f, 0.060f), 10, 8);
            // Four flared arms of a cross: up, down, left and right of the boss.
            headPiece.Wedge(new N.Vector3(0f, 0.92f, 0f), new N.Vector3(0f, 1.08f, 0f), 0.050f, 0.130f, 0.040f, new N.Vector3(1f, 0f, 0f));
            headPiece.Wedge(new N.Vector3(0f, 0.82f, 0f), new N.Vector3(0f, 0.72f, 0f), 0.050f, 0.095f, 0.040f, new N.Vector3(1f, 0f, 0f));
            headPiece.Wedge(new N.Vector3(0.05f, 0.87f, 0f), new N.Vector3(0.23f, 0.87f, 0f), 0.050f, 0.125f, 0.040f, new N.Vector3(0f, 1f, 0f));
            headPiece.Wedge(new N.Vector3(-0.05f, 0.87f, 0f), new N.Vector3(-0.23f, 0.87f, 0f), 0.050f, 0.125f, 0.040f, new N.Vector3(0f, 1f, 0f));
            Part("Dow4Mods_Crozius_Head", staff.transform, headPiece, gold);

            var skulls = new Shape();
            skulls.Ball(new N.Vector3(0f, 0.87f, 0.055f), new N.Vector3(0.042f, 0.048f, 0.030f), 8, 6);
            skulls.Ball(new N.Vector3(0f, 0.87f, -0.055f), new N.Vector3(0.042f, 0.048f, 0.030f), 8, 6);
            Part("Dow4Mods_Crozius_Skull", staff.transform, skulls, bone);
            parts.Add($"crozius in the right hand (weapon length {length:0.00}, pointing ({along.x:0.0}, {along.y:0.0}, {along.z:0.0}))");
        }

        if (offHand != null && HelsreachPlugin.GrimaldusHideShield.Value)
        {
            HideUnder(offHand);
            parts.Add("shield hidden");
        }

        if (head != null)
        {
            var helm = new GameObject("Dow4Mods_SkullHelm");
            helm.layer = layer;
            var radius = height * HelsreachPlugin.GrimaldusHelmSize.Value;
            helm.transform.position = head.position + new Vector3(0f, height * HelsreachPlugin.GrimaldusHelmLift.Value, 0f);
            helm.transform.rotation = host.rotation;
            helm.transform.localScale = new Vector3(radius, radius, radius);
            helm.transform.SetParent(head, true);
            Ours.Add(helm);

            // A death mask: built around the origin, one unit across, looking along +Z.
            var mask = new Shape();
            mask.Ball(new N.Vector3(0f, 0.08f, 0f), new N.Vector3(0.52f, 0.56f, 0.56f), 12, 10);
            mask.Ball(new N.Vector3(0f, -0.26f, 0.20f), new N.Vector3(0.34f, 0.30f, 0.34f), 10, 8);
            Part("Dow4Mods_SkullHelm_Bone", helm.transform, mask, bone);

            var sockets = new Shape();
            sockets.Ball(new N.Vector3(0.20f, 0.06f, 0.46f), new N.Vector3(0.15f, 0.13f, 0.10f), 8, 6);
            sockets.Ball(new N.Vector3(-0.20f, 0.06f, 0.46f), new N.Vector3(0.15f, 0.13f, 0.10f), 8, 6);
            sockets.Ball(new N.Vector3(0f, -0.14f, 0.52f), new N.Vector3(0.06f, 0.09f, 0.06f), 6, 5);
            sockets.Wedge(new N.Vector3(-0.20f, -0.40f, 0.50f), new N.Vector3(0.20f, -0.40f, 0.50f), 0.06f, 0.06f, 0.05f, new N.Vector3(0f, 1f, 0f));
            Part("Dow4Mods_SkullHelm_Sockets", helm.transform, sockets, pit);
            parts.Add($"skull helm on '{head.name}'");
        }

        var grow = HelsreachPlugin.GrimaldusScale.Value;
        if (grow > 0.5f && Math.Abs(grow - 1f) > 0.01f)
        {
            host.localScale = _hostScale * grow;
            parts.Add($"model size x{grow:0.00}");
        }

        _dressed++;
        if (_dressed <= 3)
        {
            Say($"dressed '{host.name}' (height {height:0.00}): {(parts.Count == 0 ? "no place found for the gear" : string.Join("; ", parts))}. " +
                $"Paint: {(lit != null ? "the engine's lit shader" : borrowed != null ? "the sword's material '" + borrowed.name + "' (" + (borrowed.shader != null ? borrowed.shader.name : "no shader") + ")" : "the body's material")}. Body material(s): {Materials(body)}.");
        }
    }

    private static string Materials(Renderer? renderer)
    {
        if (renderer == null)
        {
            return "none";
        }

        var list = renderer.sharedMaterials;
        var names = new List<string>();
        for (var i = 0; list != null && i < list.Length && i < 4; i++)
        {
            names.Add(list[i] == null ? "none" : $"{list[i].name} ({(list[i].shader != null ? list[i].shader.name : "no shader")})");
        }

        return string.Join(", ", names);
    }

    private static void Say(string what) => HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] regalia: {what}");

    /// <summary>A mesh put together from plain solids. The arithmetic is done here, not by the engine.</summary>
    private sealed class Shape
    {
        private readonly List<N.Vector3> _points = new();
        private readonly List<int> _corners = new();

        private void Quad(N.Vector3 a, N.Vector3 b, N.Vector3 c, N.Vector3 d)
        {
            var at = _points.Count;
            _points.Add(a);
            _points.Add(b);
            _points.Add(c);
            _points.Add(d);
            _corners.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
        }

        private void Triangle(N.Vector3 a, N.Vector3 b, N.Vector3 c)
        {
            var at = _points.Count;
            _points.Add(a);
            _points.Add(b);
            _points.Add(c);
            _corners.AddRange(new[] { at, at + 1, at + 2 });
        }

        /// <summary>An upright cylinder around the Y axis, closed at both ends.</summary>
        public void Cylinder(float radius, float from, float to, int sides)
        {
            for (var i = 0; i < sides; i++)
            {
                var a = Math.PI * 2 * i / sides;
                var b = Math.PI * 2 * (i + 1) / sides;
                var pa = new N.Vector3((float)Math.Cos(a) * radius, 0f, (float)Math.Sin(a) * radius);
                var pb = new N.Vector3((float)Math.Cos(b) * radius, 0f, (float)Math.Sin(b) * radius);
                var low = new N.Vector3(0f, from, 0f);
                var high = new N.Vector3(0f, to, 0f);
                Quad(pa + low, pa + high, pb + high, pb + low);
                Triangle(high, pb + high, pa + high);
                Triangle(low, pa + low, pb + low);
            }
        }

        /// <summary>A ball, or an egg when the three radii differ.</summary>
        public void Ball(N.Vector3 middle, N.Vector3 radii, int around, int rings)
        {
            N.Vector3 At(int ring, int step)
            {
                var up = Math.PI * ring / rings;
                var turn = Math.PI * 2 * step / around;
                return middle + new N.Vector3(
                    (float)(Math.Sin(up) * Math.Cos(turn)) * radii.X,
                    (float)Math.Cos(up) * radii.Y,
                    (float)(Math.Sin(up) * Math.Sin(turn)) * radii.Z);
            }

            for (var ring = 0; ring < rings; ring++)
            {
                for (var step = 0; step < around; step++)
                {
                    Quad(At(ring, step), At(ring, step + 1), At(ring + 1, step + 1), At(ring + 1, step));
                }
            }
        }

        /// <summary>A flat arm that widens from its start to its end: one arm of a cross.</summary>
        public void Wedge(N.Vector3 start, N.Vector3 end, float startWidth, float endWidth, float thickness, N.Vector3 across)
        {
            var along = N.Vector3.Normalize(end - start);
            var side = N.Vector3.Normalize(across);
            var deep = N.Vector3.Normalize(N.Vector3.Cross(along, side)) * (thickness * 0.5f);
            var s = side * (startWidth * 0.5f);
            var e = side * (endWidth * 0.5f);
            var a0 = start - s - deep;
            var a1 = start + s - deep;
            var a2 = start + s + deep;
            var a3 = start - s + deep;
            var b0 = end - e - deep;
            var b1 = end + e - deep;
            var b2 = end + e + deep;
            var b3 = end - e + deep;
            Quad(a0, a1, a2, a3);
            Quad(b1, b0, b3, b2);
            Quad(a0, b0, b1, a1);
            Quad(a1, b1, b2, a2);
            Quad(a2, b2, b3, a3);
            Quad(a3, b3, b0, a0);
        }

        /// <summary>The engine's mesh. Every face is drawn from both sides, so the winding of a face does not matter.</summary>
        public Mesh Build(string name)
        {
            var count = _points.Count;
            var points = new Il2CppStructArray<Vector3>(count * 2);
            var normals = new Il2CppStructArray<Vector3>(count * 2);
            var corners = new Il2CppStructArray<int>(_corners.Count * 2);
            var facing = new N.Vector3[count];
            for (var i = 0; i + 2 < _corners.Count; i += 3)
            {
                var a = _points[_corners[i]];
                var b = _points[_corners[i + 1]];
                var c = _points[_corners[i + 2]];
                var normal = N.Vector3.Cross(b - a, c - a);
                if (normal.LengthSquared() > 1e-12f)
                {
                    normal = N.Vector3.Normalize(normal);
                }

                facing[_corners[i]] = normal;
                facing[_corners[i + 1]] = normal;
                facing[_corners[i + 2]] = normal;
            }

            for (var i = 0; i < count; i++)
            {
                var p = _points[i];
                var n = facing[i];
                points[i] = new Vector3(p.X, p.Y, p.Z);
                points[count + i] = new Vector3(p.X, p.Y, p.Z);
                normals[i] = new Vector3(n.X, n.Y, n.Z);
                normals[count + i] = new Vector3(-n.X, -n.Y, -n.Z);
            }

            for (var i = 0; i + 2 < _corners.Count; i += 3)
            {
                corners[i] = _corners[i];
                corners[i + 1] = _corners[i + 1];
                corners[i + 2] = _corners[i + 2];
                var back = _corners.Count + i;
                corners[back] = count + _corners[i];
                corners[back + 1] = count + _corners[i + 2];
                corners[back + 2] = count + _corners[i + 1];
            }

            var mesh = new Mesh();
            mesh.name = name;
            mesh.vertices = points;
            mesh.normals = normals;
            mesh.triangles = corners;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
