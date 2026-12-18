using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Dow4Mods.Helsreach;

/// <summary>
/// A camera of the mod's own, for close pictures of a place on the map. It renders to a file beside the plugin
/// and leaves the game's camera alone. A test aid: nothing here runs unless a picture is asked for.
/// </summary>
internal static class Lens
{
    private static readonly Queue<(Vector3 Target, string File, float Back, float Up, float Turn)> Wanted = new();

    /// <summary>Asks for a picture of a point in the world; it is taken on the next frame.</summary>
    internal static void Ask(Vector3 target, string file, float back = 9f, float up = 6f, float turn = 0f) => Wanted.Enqueue((target, file, back, up, turn));

    /// <summary>Called once a frame from the mod's own component.</summary>
    internal static void Frame()
    {
        if (Wanted.Count == 0)
        {
            return;
        }

        var (target, file, back, up, turn) = Wanted.Dequeue();
        try
        {
            Shoot(target, file, back, up, turn);
        }
        catch (Exception e)
        {
            HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] lens: no picture ({Path.GetFileName(file)}): {e.GetType().Name}: {e.Message}");
        }
    }

    private static void Shoot(Vector3 target, string file, float back, float up, float turn)
    {
        const int width = 1280;
        const int height = 720;
        var main = Camera.main;
        var holder = new GameObject("Dow4Mods_Lens");
        RenderTexture? picture = null;
        Texture2D? copy = null;
        try
        {
            var camera = holder.AddComponent<Camera>();
            if (main != null)
            {
                camera.CopyFrom(main);
            }

            camera.enabled = false;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 900f;
            // The game keeps its picture sharp at its own camera's distance and soft nearer than that. So the
            // picture is taken from that distance with a long lens, framed as if from close by.
            var wanted = (float)Math.Sqrt(back * back + up * up);
            var stand = wanted;
            if (main != null)
            {
                var forward = main.transform.forward;
                var high = main.transform.position.y - target.y;
                if (forward.y < -0.15f && high > 1f)
                {
                    stand = Math.Max(wanted, high / -forward.y);
                }
            }

            camera.fieldOfView = (float)(2.0 * Math.Atan(Math.Tan(16.0 * Math.PI / 180.0) * wanted / stand) * 180.0 / Math.PI);
            var angle = (turn + 217f) * Math.PI / 180.0;
            var reach = stand / wanted;
            holder.transform.position = target + new Vector3((float)Math.Sin(angle) * back * reach, up * reach, (float)Math.Cos(angle) * back * reach);
            holder.transform.LookAt(target + new Vector3(0f, 1.2f, 0f));
            picture = new RenderTexture(width, height, 24);
            camera.targetTexture = picture;
            camera.Render();

            var before = RenderTexture.active;
            RenderTexture.active = picture;
            copy = new Texture2D(width, height, TextureFormat.RGB24, false);
            copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            copy.Apply();
            RenderTexture.active = before;
            camera.targetTexture = null;

            byte[]? bytes = null;
            try
            {
                bytes = ImageConversion.EncodeToPNG(copy);
            }
            catch
            {
                // The game may not carry the engine's own encoder; ours follows.
            }

            if (bytes == null || bytes.Length == 0)
            {
                bytes = Png(copy.GetPixels32(), width, height);
            }

            File.WriteAllBytes(file, bytes);
            HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] lens: picture of ({target.x:0.0}, {target.y:0.0}, {target.z:0.0}) written as {Path.GetFileName(file)} ({bytes.Length / 1024} KB). Main camera: {(main == null ? "none" : main.name)}.");
        }
        finally
        {
            if (copy != null)
            {
                UnityEngine.Object.Destroy(copy);
            }

            if (picture != null)
            {
                picture.Release();
                UnityEngine.Object.Destroy(picture);
            }

            UnityEngine.Object.Destroy(holder);
        }
    }

    // ---------- a small PNG writer (8-bit RGB, no filter) ----------

    private static byte[] Png(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32> pixels, int width, int height)
    {
        var raw = new byte[height * (1 + width * 3)];
        var at = 0;
        for (var y = height - 1; y >= 0; y--)
        {
            raw[at++] = 0;
            for (var x = 0; x < width; x++)
            {
                var p = pixels[y * width + x];
                raw[at++] = p.r;
                raw[at++] = p.g;
                raw[at++] = p.b;
            }
        }

        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, System.IO.Compression.CompressionLevel.Fastest, true))
        {
            z.Write(raw, 0, raw.Length);
        }

        using var file = new MemoryStream();
        file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13];
        WriteInt(header, 0, width);
        WriteInt(header, 4, height);
        header[8] = 8;
        header[9] = 2;
        Chunk(file, "IHDR", header);
        Chunk(file, "IDAT", packed.ToArray());
        Chunk(file, "IEND", Array.Empty<byte>());
        return file.ToArray();
    }

    private static void WriteInt(byte[] into, int at, int value)
    {
        into[at] = (byte)(value >> 24);
        into[at + 1] = (byte)(value >> 16);
        into[at + 2] = (byte)(value >> 8);
        into[at + 3] = (byte)value;
    }

    private static void Chunk(Stream file, string kind, byte[] data)
    {
        var length = new byte[4];
        WriteInt(length, 0, data.Length);
        file.Write(length);
        var body = new byte[4 + data.Length];
        for (var i = 0; i < 4; i++)
        {
            body[i] = (byte)kind[i];
        }

        Buffer.BlockCopy(data, 0, body, 4, data.Length);
        file.Write(body);
        var sum = new byte[4];
        WriteInt(sum, 0, (int)Crc(body));
        file.Write(sum);
    }

    private static uint[]? _table;

    private static uint Crc(byte[] data)
    {
        if (_table == null)
        {
            _table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                var c = n;
                for (var k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                }

                _table[n] = c;
            }
        }

        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc = _table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }
}