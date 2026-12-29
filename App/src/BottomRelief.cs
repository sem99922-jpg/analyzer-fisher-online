using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace FisherLogger
{
    /// <summary>
    /// Compact terrain-derived relief classification.
    /// Classes are calculated from the game's extracted TerrainData depth grid;
    /// they are NOT ground-material labels sent by the server.
    /// </summary>
    public static class BottomRelief
    {
        public sealed class Result
        {
            public int Code { get; init; }
            public string Name { get; init; } = "";
            public string Confidence { get; init; } = "";
            public string WaterName { get; init; } = "";
        }

        private sealed class Entry
        {
            public uint Id;
            public string Name = "", File = "", Sha = "", Confidence = "";
            public double MinX, MaxX, MinZ, MaxZ;
            public int Width, Height;
            public byte[]? Values;
        }

        private static readonly object Sync = new();
        private static Dictionary<uint, Entry>? _entries;
        private static readonly Dictionary<int, string> Names = new()
        {
            [0] = "нет данных",
            [1] = "стол",
            [2] = "склон",
            [3] = "бровка",
            [4] = "яма",
            [5] = "отмель",
            [6] = "банка",
            [7] = "пологий склон"
        };

        public static Action<string>? Log;

        public static Result? At(uint? waterbodyId, double x, double z)
            => TryAt(waterbodyId, x, z, out var result, out _) ? result : null;

        /// <summary>
        /// Samples the relief grid and returns a user-readable reason when no class can be shown.
        /// This distinguishes an unsupported waterbody from a missing file or out-of-range position.
        /// </summary>
        public static bool TryAt(uint? waterbodyId, double x, double z, out Result? result, out string status)
        {
            result = null;
            status = "нет ID водоёма";
            if (!waterbodyId.HasValue || waterbodyId.Value == 0 ||
                !double.IsFinite(x) || !double.IsFinite(z))
                return false;

            lock (Sync)
            {
                EnsureRegistry();
                if (_entries == null || !_entries.TryGetValue(waterbodyId.Value, out var e))
                {
                    status = "нет карты №" + waterbodyId.Value;
                    return false;
                }
                if (x < e.MinX || x > e.MaxX || z < e.MinZ || z > e.MaxZ)
                {
                    status = "координаты вне карты";
                    return false;
                }

                if (e.Values == null && !LoadGrid(e))
                {
                    status = "сетка не загрузилась";
                    return false;
                }

                int ix = (int)Math.Floor((x - e.MinX) / (e.MaxX - e.MinX) * e.Width);
                int iy = (int)Math.Floor((e.MaxZ - z) / (e.MaxZ - e.MinZ) * e.Height);
                ix = Math.Clamp(ix, 0, e.Width - 1);
                iy = Math.Clamp(iy, 0, e.Height - 1);
                int code = e.Values![iy * e.Width + ix];
                if (code == 0)
                {
                    status = "нет данных в этой точке";
                    return false;
                }

                result = new Result
                {
                    Code = code,
                    Name = Names.TryGetValue(code, out var name) ? name : "неизвестный класс",
                    Confidence = e.Confidence,
                    WaterName = e.Name
                };
                status = e.Name;
                return true;
            }
        }

        private static void EnsureRegistry()
        {
            if (_entries != null) return;
            _entries = new Dictionary<uint, Entry>();
            string path = IconLoader.ResolvePath("assets/bathymetry/relief/relief_registry.json");
            if (!File.Exists(path))
            {
                Log?.Invoke("[BOTTOM] нет компактного реестра рельефа: " + path);
                return;
            }

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("waterbodies", out var waters) ||
                    waters.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("в реестре нет списка waterbodies");

                foreach (var w in waters.EnumerateArray())
                {
                    var e = new Entry
                    {
                        Id = (uint)w.GetProperty("location_id").GetInt32(),
                        Name = GetString(w, "name"),
                        File = GetString(w, "file"),
                        Sha = GetString(w, "sha256"),
                        Confidence = GetString(w, "confidence"),
                        MinX = w.GetProperty("min_x").GetDouble(),
                        MaxX = w.GetProperty("max_x").GetDouble(),
                        MinZ = w.GetProperty("min_z").GetDouble(),
                        MaxZ = w.GetProperty("max_z").GetDouble(),
                        Width = w.GetProperty("width").GetInt32(),
                        Height = w.GetProperty("height").GetInt32()
                    };
                    if (e.Id == 0 || string.IsNullOrWhiteSpace(e.File) ||
                        e.Width <= 0 || e.Height <= 0 ||
                        !(e.MaxX > e.MinX) || !(e.MaxZ > e.MinZ))
                        continue;
                    _entries[e.Id] = e;
                }
                Log?.Invoke("[BOTTOM] загружен реестр рельефа: " + _entries.Count + " водоёмов");
            }
            catch (Exception ex)
            {
                _entries.Clear();
                Log?.Invoke("[BOTTOM] ошибка реестра рельефа: " + ex.Message);
            }
        }

        private static string GetString(JsonElement e, string key) =>
            e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        private static bool LoadGrid(Entry e)
        {
            try
            {
                string path = IconLoader.ResolvePath("assets/bathymetry/relief/" + Path.GetFileName(e.File));
                if (!File.Exists(path))
                {
                    Log?.Invoke("[BOTTOM] нет сетки рельефа водоёма " + e.Id + ": " + Path.GetFileName(path));
                    return false;
                }

                byte[] compressed = File.ReadAllBytes(path);
                if (!string.IsNullOrWhiteSpace(e.Sha))
                {
                    string sha = Convert.ToHexString(SHA256.HashData(compressed));
                    if (!sha.Equals(e.Sha, StringComparison.OrdinalIgnoreCase))
                    {
                        Log?.Invoke("[BOTTOM] SHA-256 сетки не совпадает для водоёма " + e.Id);
                        return false;
                    }
                }

                using var input = new MemoryStream(compressed);
                using var gz = new GZipStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream(e.Width * e.Height);
                gz.CopyTo(output);
                if (output.Length != (long)e.Width * e.Height)
                {
                    Log?.Invoke("[BOTTOM] неверный размер сетки рельефа для водоёма " + e.Id);
                    return false;
                }
                e.Values = output.ToArray();
                Log?.Invoke("[BOTTOM] рельеф загружен: " + e.Name + " (" + e.Width + "×" + e.Height + ")");
                return true;
            }
            catch (Exception ex)
            {
                Log?.Invoke("[BOTTOM] не удалось загрузить рельеф " + e.Id + ": " + ex.Message);
                return false;
            }
        }
    }
}
