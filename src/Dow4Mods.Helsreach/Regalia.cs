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
/// art) and fixes them to a hero on foot: the Terminator captain, whose thunder hammer and storm shield are
/// separate parts that can be hidden, and whose head is bare. The crozius is held where the hammer was; the
/// skull helm sits over his head. Both follow the model every frame.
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
    private static bool _missed;
    private static Transform? _crozius;
    private static Transform? _helm;
    private static Transform? _hand;
    private static Transform? _weaponHead;
    private static Transform? _shoulderLeft;
    private static Transform? _shoulderRight;
    private static Transform? _chest;
    private static float _chestHigh = 1.8f;
    private static float _croziusUnit = 0.3f;

    /// <summary>How high the ground is where he stands (a test aid: the camera aims at that height). 0 when not known.</summary>
    internal static float Ground
    {
        get
        {
            try
            {
                return _host != null && _host.gameObject.activeInHierarchy ? _host.position.y : 0f;
            }
            catch
            {
                return 0f;
            }
        }
    }

    /// <summary>Every frame: the crozius goes where the hidden weapon is, the helm where the head is.</summary>
    private static void Follow()
    {
        try
        {
            var host = _host;
            if (host == null || !host.gameObject.activeInHierarchy)
            {
                return;
            }

            var up = host.up;
            var tall = _chestHigh * host.lossyScale.y;
            if (_crozius != null && _hand != null && _weaponHead != null)
            {
                var axis = _weaponHead.position - _hand.position;
                if (axis.sqrMagnitude > 0.0001f)
                {
                    axis = axis.normalized;
                    var face = host.forward - axis * Vector3.Dot(host.forward, axis);
                    if (face.sqrMagnitude < 0.01f)
                    {
                        face = host.right - axis * Vector3.Dot(host.right, axis);
                    }

                    _crozius.position = _weaponHead.position - axis * (_croziusUnit * host.lossyScale.y * HelsreachPlugin.GrimaldusCroziusBack.Value);
                    _crozius.rotation = Quaternion.LookRotation(face.normalized, axis) * Quaternion.AngleAxis(HelsreachPlugin.GrimaldusCroziusTurn.Value, new Vector3(0f, 1f, 0f));
                }
            }

            if (_helm != null)
            {
                var centre = host.position + up * (tall * 1.4f);
                var forward = host.forward;
                if (_shoulderLeft != null && _shoulderRight != null)
                {
                    // The head sits between the shoulder plates and looks square off the line between them.
                    centre = (_shoulderLeft.position + _shoulderRight.position) * 0.5f;
                    var across = _shoulderRight.position - _shoulderLeft.position;
                    var square = Vector3.Cross(across.normalized, up) + host.forward;
                    if (square.sqrMagnitude > 0.01f)
                    {
                        forward = square.normalized;
                    }
                }
                else if (_chest != null)
                {
                    centre = _chest.position + up * (tall * 0.27f);
                }

                _helm.position = centre + up * (tall * HelsreachPlugin.GrimaldusHelmLift.Value) + forward * (tall * HelsreachPlugin.GrimaldusHelmForward.Value);
                _helm.rotation = Quaternion.LookRotation(forward, up) * Quaternion.AngleAxis(HelsreachPlugin.GrimaldusHelmTurn.Value, new Vector3(0f, 1f, 0f));
            }
        }
        catch
        {
            // The model went back to the game's pool between two frames; the next look sorts it out.
        }
    }

    private static void FindAll(Transform root, Func<string, bool> wanted, List<Transform> found, int depth = 0)
    {
        if (depth > 24)
        {
            return;
        }

        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            if (wanted(child.name))
            {
                found.Add(child);
            }
            else
            {
                FindAll(child, wanted, found, depth + 1);
            }
        }
    }

    /// <summary>The model a part belongs to: the highest thing above it that the game made from a template.</summary>
    private static Transform Root(Transform part)
    {
        var best = part;
        var at = part;
        for (var i = 0; i < 32 && at != null; i++)
        {
            if (at.name.EndsWith("(Clone)", StringComparison.Ordinal))
            {
                best = at;
            }

            at = at.parent;
        }

        return best;
    }

    /// <summary>A test aid: the models standing near a place, each with its distance, and in full with every part it is drawn from.</summary>
    internal static string Near(Vector3 spot, float within, bool full)
    {
        var seen = new Dictionary<IntPtr, (Transform Root, float Distance)>();
        var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<SkinnedMeshRenderer>());
        for (var i = 0; i < all.Length; i++)
        {
            var one = all[i]?.TryCast<SkinnedMeshRenderer>();
            if (one == null || !one.gameObject.activeInHierarchy)
            {
                continue;
            }

            var root = Root(one.transform);
            var distance = Flat(root.position, spot);
            if (distance <= within && !seen.ContainsKey(root.Pointer))
            {
                seen[root.Pointer] = (root, distance);
            }
        }

        if (seen.Count == 0)
        {
            return "none";
        }

        var ordered = seen.Values.OrderBy(v => v.Distance).Take(8).ToList();
        if (!full)
        {
            return string.Join("; ", ordered.Select(v => $"{v.Root.name} at {v.Distance:0.0}"));
        }

        var text = new System.Text.StringBuilder();
        foreach (var (root, distance) in ordered)
        {
            text.AppendLine($"--- {root.name}, {distance:0.0} from the place");
            Names(root, "  ", text);
        }

        return text.ToString();
    }

    internal static void Reset()
    {
        Entity = -1;
        _dressed = 0;
        Undress();
    }

    /// <summary>Takes the gear off and puts it on again with the config as it now is (for tuning while the game runs).</summary>
    internal static void Redress()
    {
        _dressed = 0;
        _described = false;
        _missed = false;
        Undress();
        _nextLook = 0f;
    }

    /// <summary>Once a frame: keeps the gear on whichever model the game uses for the Reclusiarch.</summary>
    internal static void Frame()
    {
        if (Entity < 0 || !HelsreachPlugin.GrimaldusDress.Value)
        {
            return;
        }

        Follow();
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
            else if (!_missed)
            {
                _missed = true;
                Say($"no model with '{HelsreachPlugin.GrimaldusModel.Value}' in its name stands at ({spot.x:0.0}, {spot.z:0.0}). Models near there: {Near(spot, 4f, false)}");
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

    /// <summary>Makes the model nearest the spot whose name holds the word this many times its size. True when one was found.</summary>
    internal static bool Enlarge(Vector3 spot, string word, float within, float scale)
    {
        Transform? best = null;
        var bestDistance = within;
        var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<SkinnedMeshRenderer>());
        for (var i = 0; i < all.Length; i++)
        {
            var one = all[i]?.TryCast<SkinnedMeshRenderer>();
            if (one == null)
            {
                continue;
            }

            var root = Root(one.transform);
            if (!root.name.Contains(word, StringComparison.OrdinalIgnoreCase))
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

        if (best == null)
        {
            return false;
        }

        best.localScale = new Vector3(scale, scale, scale);
        return true;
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

            var root = Root(one.transform);
            if (word.Length > 0 && !root.name.Contains(word, StringComparison.OrdinalIgnoreCase))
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
        _crozius = null;
        _helm = null;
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
        var drawn = string.Empty;
        try
        {
            var skinned = at.GetComponent<SkinnedMeshRenderer>();
            var plain = at.GetComponent<MeshFilter>();
            if (skinned != null && skinned.sharedMesh != null)
            {
                var b = skinned.sharedMesh.bounds;
                drawn = $"  [skinned '{skinned.sharedMesh.name}' {skinned.sharedMesh.vertexCount} points, {skinned.bones?.Length ?? 0} joints, root joint {(skinned.rootBone != null ? skinned.rootBone.name : "none")}, box middle ({b.center.x:0.00}, {b.center.y:0.00}, {b.center.z:0.00}) size ({b.size.x:0.00}, {b.size.y:0.00}, {b.size.z:0.00}), drawn {skinned.enabled}]";
            }
            else if (plain != null && plain.sharedMesh != null)
            {
                var b = plain.sharedMesh.bounds;
                drawn = $"  [fixed '{plain.sharedMesh.name}' {plain.sharedMesh.vertexCount} points, box middle ({b.center.x:0.00}, {b.center.y:0.00}, {b.center.z:0.00}) size ({b.size.x:0.00}, {b.size.y:0.00}, {b.size.z:0.00})]";
            }
        }
        catch
        {
            // A note for the builder only.
        }

        text.AppendLine($"{indent}{at.name}  local ({p.x:0.00}, {p.y:0.00}, {p.z:0.00})  scale {at.lossyScale.x:0.00}  shown {at.gameObject.activeInHierarchy}{drawn}");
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
        const StringComparison Any = StringComparison.OrdinalIgnoreCase;
        _host = host;
        _hostScale = host.localScale;
        var grow = HelsreachPlugin.GrimaldusScale.Value;
        if (grow > 0.5f && Math.Abs(grow - 1f) > 0.01f)
        {
            host.localScale = _hostScale * grow;
        }

        var part = (HelsreachPlugin.GrimaldusWeaponPart.Value ?? string.Empty).Trim();
        _hand = Find(host, n => n.Equals("eff_R_hand", Any)) ?? Find(host, n => n.Equals("att_R_hand", Any));
        _weaponHead = part.Length > 0 ? Find(host, n => n.Equals("eff_" + part, Any)) : null;
        _shoulderLeft = Find(host, n => n.Contains("L_shoulderpauldron", Any));
        _shoulderRight = Find(host, n => n.Contains("R_shoulderpauldron", Any));
        _chest = Find(host, n => n.Contains("spline03", Any) || n.Contains("spine03", Any));
        var body = host.GetComponentInChildren<SkinnedMeshRenderer>(false);
        var layer = body != null ? body.gameObject.layer : host.gameObject.layer;
        // The model's own measure: how high its chest joint sits. Steadier than the outline, which changes as it moves.
        _chestHigh = _chest != null ? host.InverseTransformPoint(_chest.position).y : 0f;
        if (_chestHigh < 0.3f || _chestHigh > 20f)
        {
            _chestHigh = 1.8f;
        }

        if (!_described)
        {
            _described = true;
            try
            {
                var text = new System.Text.StringBuilder();
                text.AppendLine($"The Reclusiarch's host model, as the game builds it. Written by {HelsreachPlugin.Name} {HelsreachPlugin.Version}.");
                text.AppendLine($"chest joint height {_chestHigh:0.00}; layer {layer}; body material(s): {Materials(body)}");
                Names(host, string.Empty, text);
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location) ?? ".", "reclusiarch_host.txt"), text.ToString());
            }
            catch
            {
                // A note for the builder only.
            }
        }

        var parts = new List<string>();

        // What he does not carry: the parts named in the config are no longer drawn while he wears the gear.
        var gone = new List<string>();
        foreach (var word in (HelsreachPlugin.GrimaldusHide.Value ?? string.Empty).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0))
        {
            var found = new List<Transform>();
            FindAll(host, n => n.Equals(word, Any), found);
            foreach (var one in found)
            {
                var renderers = one.GetComponentsInChildren<Renderer>(true);
                for (var i = 0; i < renderers.Length; i++)
                {
                    var renderer = renderers[i];
                    if (renderer != null)
                    {
                        renderer.forceRenderingOff = true;
                        Hidden.Add(renderer);
                    }
                }

                gone.Add($"{one.name} ({renderers.Length})");
            }
        }

        if (gone.Count > 0)
        {
            parts.Add("not drawn: " + string.Join(", ", gone));
        }

        var lit = Shader.Find("HDRP/Lit");
        Material Paint(Color colour, float metal, float smooth)
        {
            var made = lit != null ? new Material(lit) : new Material(body!.sharedMaterial);
            made.name = "Dow4Mods_Regalia";
            made.SetColor("_BaseColor", colour);
            made.SetColor("_Color", colour);
            made.SetFloat("_Metallic", metal);
            made.SetFloat("_Smoothness", smooth);
            return made;
        }

        var bone = Paint(new Color(0.78f, 0.74f, 0.60f), 0f, 0.30f);
        var gold = Paint(new Color(0.80f, 0.58f, 0.17f), 0.25f, 0.60f);
        var iron = Paint(new Color(0.09f, 0.09f, 0.10f), 0.3f, 0.45f);
        var pit = Paint(new Color(0.005f, 0.005f, 0.005f), 0f, 0.05f);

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

        if (_hand != null && _weaponHead != null && HelsreachPlugin.GrimaldusCrozius.Value)
        {
            // The crozius, built around the middle of its head in units of that head's size; its haft runs down -Y.
            var top = new GameObject("Dow4Mods_Crozius");
            top.layer = layer;
            top.transform.SetParent(host, false);
            _croziusUnit = _chestHigh * HelsreachPlugin.GrimaldusCroziusSize.Value;
            top.transform.localScale = new Vector3(_croziusUnit, _croziusUnit, _croziusUnit);
            Ours.Add(top);
            _crozius = top.transform;
            var haft = _chestHigh * HelsreachPlugin.GrimaldusCroziusLength.Value / _croziusUnit;
            var thin = 0.026f * _chestHigh / _croziusUnit;

            var core = new Shape();
            core.Box(new N.Vector3(0f, 0f, 0f), new N.Vector3(1.16f, 1.16f, 1.16f));
            core.Cylinder(thin * 1.9f, -1.10f, -0.58f, 10);
            core.Cylinder(thin * 1.45f, -haft * 0.80f, -haft * 0.42f, 10);
            Part("Dow4Mods_Crozius_Core", top.transform, core, iron);

            var wings = new Shape();
            // A cross with flared arms, seen from the front and the back; the haft and its pommel.
            wings.Wedge(new N.Vector3(0f, 0.50f, 0f), new N.Vector3(0f, 1.55f, 0f), 0.42f, 0.95f, 0.34f, new N.Vector3(1f, 0f, 0f));
            wings.Wedge(new N.Vector3(0.50f, 0f, 0f), new N.Vector3(1.45f, 0f, 0f), 0.42f, 0.95f, 0.34f, new N.Vector3(0f, 1f, 0f));
            wings.Wedge(new N.Vector3(-0.50f, 0f, 0f), new N.Vector3(-1.45f, 0f, 0f), 0.42f, 0.95f, 0.34f, new N.Vector3(0f, 1f, 0f));
            wings.Wedge(new N.Vector3(0f, -0.50f, 0f), new N.Vector3(0f, -0.95f, 0f), 0.42f, 0.70f, 0.34f, new N.Vector3(1f, 0f, 0f));
            wings.Box(new N.Vector3(0f, 0f, 0f), new N.Vector3(1.24f, 1.24f, 0.50f));
            wings.Cylinder(thin, -haft, -0.58f, 10);
            wings.Ball(new N.Vector3(0f, -haft, 0f), new N.Vector3(thin * 2.2f, thin * 2.2f, thin * 2.2f), 8, 6);
            Part("Dow4Mods_Crozius_Cross", top.transform, wings, gold);

            var faces = new Shape();
            faces.Skull(new N.Vector3(0f, 0.02f, 0.60f), 0.40f, 1f);
            faces.Skull(new N.Vector3(0f, 0.02f, -0.60f), 0.40f, -1f);
            Part("Dow4Mods_Crozius_Skull", top.transform, faces, bone);
            var eyes = new Shape();
            eyes.Sockets(new N.Vector3(0f, 0.02f, 0.60f), 0.40f, 1f);
            eyes.Sockets(new N.Vector3(0f, 0.02f, -0.60f), 0.40f, -1f);
            Part("Dow4Mods_Crozius_Sockets", top.transform, eyes, pit);
            parts.Add($"crozius between '{_hand.name}' and '{_weaponHead.name}' ({(_weaponHead.position - _hand.position).magnitude:0.00} apart)");
        }

        if (HelsreachPlugin.GrimaldusHelm.Value)
        {
            var helm = new GameObject("Dow4Mods_SkullHelm");
            helm.layer = layer;
            helm.transform.SetParent(host, false);
            var radius = _chestHigh * HelsreachPlugin.GrimaldusHelmSize.Value;
            helm.transform.localScale = new Vector3(radius, radius, radius);
            Ours.Add(helm);
            _helm = helm.transform;

            // A death mask around the origin, about two units across, looking along +Z.
            var mask = new Shape();
            mask.Skull(new N.Vector3(0f, 0f, 0f), 1f, 1f);
            Part("Dow4Mods_SkullHelm_Bone", helm.transform, mask, bone);
            var sockets = new Shape();
            sockets.Sockets(new N.Vector3(0f, 0f, 0f), 1f, 1f);
            Part("Dow4Mods_SkullHelm_Sockets", helm.transform, sockets, pit);
            parts.Add(_shoulderLeft != null && _shoulderRight != null ? "skull helm between the shoulder plates" : "skull helm above the chest joint");
        }

        if (grow > 0.5f && Math.Abs(grow - 1f) > 0.01f)
        {
            parts.Add($"model size x{grow:0.00}");
        }

        Follow();
        _dressed++;
        if (_dressed <= 3)
        {
            Say($"dressed '{host.name}' (chest joint at {_chestHigh:0.00}): {(parts.Count == 0 ? "no place found for the gear" : string.Join("; ", parts))}. " +
                $"Paint: {(lit != null ? "the engine's lit shader" : "the body's material")}.");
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

        /// <summary>A box around a middle point.</summary>
        public void Box(N.Vector3 middle, N.Vector3 size)
        {
            var h = size * 0.5f;
            N.Vector3 P(float x, float y, float z) => middle + new N.Vector3(x * h.X, y * h.Y, z * h.Z);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1));
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));
            Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1));
            Quad(P(1, -1, -1), P(1, -1, 1), P(1, 1, 1), P(1, 1, -1));
            Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1));
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1));
        }

        /// <summary>The bone of a skull: a round crown, cheekbones and a narrower jaw. Faces +Z, or -Z when facing is -1.</summary>
        public void Skull(N.Vector3 middle, float size, float facing)
        {
            N.Vector3 At(float x, float y, float z) => middle + new N.Vector3(x, y, z * facing) * size;
            N.Vector3 R(float x, float y, float z) => new N.Vector3(x, y, z) * size;
            Ball(At(0f, 0.16f, -0.04f), R(0.94f, 0.90f, 1.00f), 14, 10);
            Ball(At(0f, -0.52f, 0.34f), R(0.56f, 0.46f, 0.52f), 10, 8);
            Ball(At(0.48f, -0.22f, 0.52f), R(0.30f, 0.20f, 0.26f), 8, 6);
            Ball(At(-0.48f, -0.22f, 0.52f), R(0.30f, 0.20f, 0.26f), 8, 6);
            Ball(At(0f, 0.30f, 0.74f), R(0.62f, 0.20f, 0.26f), 10, 6);
            // Teeth: a row of small blocks along the jaw.
            for (var i = -2; i <= 2; i++)
            {
                Box(At(i * 0.16f, -0.62f, 0.80f), R(0.12f, 0.26f, 0.12f));
            }
        }

        /// <summary>The dark of a skull: eye sockets, the nose and the line of the mouth.</summary>
        public void Sockets(N.Vector3 middle, float size, float facing)
        {
            N.Vector3 At(float x, float y, float z) => middle + new N.Vector3(x, y, z * facing) * size;
            N.Vector3 R(float x, float y, float z) => new N.Vector3(x, y, z) * size;
            Ball(At(0.36f, 0.06f, 0.80f), R(0.26f, 0.24f, 0.22f), 10, 7);
            Ball(At(-0.36f, 0.06f, 0.80f), R(0.26f, 0.24f, 0.22f), 10, 7);
            Ball(At(0f, -0.26f, 0.88f), R(0.10f, 0.18f, 0.12f), 6, 5);
            Box(At(0f, -0.48f, 0.84f), R(0.86f, 0.05f, 0.10f));
            for (var i = -1; i <= 2; i++)
            {
                Box(At(i * 0.16f - 0.08f, -0.62f, 0.86f), R(0.03f, 0.24f, 0.06f));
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
