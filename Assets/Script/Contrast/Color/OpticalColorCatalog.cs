using System;
using System.Collections.Generic;

namespace Contrast.Color
{
    /// <summary>
    /// Immutable descriptor for a selectable optical color option in the Newton wavelength quiz
    /// and its canonical telemetry code.
    /// </summary>
    public readonly struct OpticalColorEntry
    {
        public readonly int Index;
        public readonly string Code;
        public readonly string LabelVi;
        public readonly bool IsSpectral;
        public readonly float MinNm;
        public readonly float MaxNm;

        public OpticalColorEntry(int index, string code, string labelVi, bool isSpectral, float minNm = 0f, float maxNm = 0f)
        {
            Index = index;
            Code = code;
            LabelVi = labelVi;
            IsSpectral = isSpectral;
            MinNm = minNm;
            MaxNm = maxNm;
        }
    }

    /// <summary>
    /// Single Source of Truth (18 colors) for monochromatic wavelength classification,
    /// end-of-level Newton quiz options/distractors, answer grading, and telemetry color codes.
    /// </summary>
    public static class OpticalColorCatalog
    {
        private static readonly OpticalColorEntry[] Entries =
        {
            // 1. Monochromatic visible spectrum bands (380 - 760 nm)
            new OpticalColorEntry(0,  "VIOLET",      "Tím",        true,  380f, 435f),
            new OpticalColorEntry(1,  "INDIGO",      "Chàm",       true,  435f, 455f),
            new OpticalColorEntry(2,  "BLUE",        "Xanh dương", true,  455f, 495f), // L03: 470 nm
            new OpticalColorEntry(3,  "CYAN",        "Xanh lơ",    true,  495f, 510f),
            new OpticalColorEntry(4,  "GREEN",       "Lục",        true,  510f, 570f), // L01: 550 nm
            new OpticalColorEntry(5,  "YELLOW",      "Vàng",       true,  570f, 590f),
            new OpticalColorEntry(6,  "ORANGE",      "Cam",        true,  590f, 620f),
            new OpticalColorEntry(7,  "RED",         "Đỏ",         true,  620f, 760f), // L02: 650 nm

            // 2. Non-monochromatic / composite / gameplay phase distractors
            new OpticalColorEntry(8,  "WHITE",       "Trắng",      false),
            new OpticalColorEntry(9,  "BLACK",       "Đen",        false),
            new OpticalColorEntry(10, "GRAY",        "Xám",        false),
            new OpticalColorEntry(11, "MAGENTA",     "Đỏ tím",     false),
            new OpticalColorEntry(12, "PINK",        "Hồng",       false),
            new OpticalColorEntry(13, "BROWN",       "Nâu",        false),

            // 3. Non-visible electromagnetic bands & metallic/compound distractors
            new OpticalColorEntry(14, "ULTRAVIOLET", "Tử ngoại",   false),
            new OpticalColorEntry(15, "INFRARED",    "Hồng ngoại", false),
            new OpticalColorEntry(16, "TURQUOISE",   "Xanh ngọc",  false),
            new OpticalColorEntry(17, "SILVER",      "Bạc",        false)
        };

        private static readonly Dictionary<string, int> IndexByCode = BuildIndexByCode();
        private static readonly Dictionary<string, int> IndexByLabelVi = BuildIndexByLabelVi();

        public static IReadOnlyList<OpticalColorEntry> All => Entries;
        public static int Count => Entries.Length;

        public static OpticalColorEntry GetByIndex(int index)
        {
            if (index < 0 || index >= Entries.Length)
                return Entries[4]; // Default fallback: GREEN
            return Entries[index];
        }

        /// <summary>
        /// Resolves a measured monochromatic wavelength (in nm) to its authoritative visible spectrum entry.
        /// </summary>
        public static OpticalColorEntry FromWavelengthNm(float wavelengthNm)
        {
            if (float.IsNaN(wavelengthNm) || float.IsInfinity(wavelengthNm))
                return Entries[4]; // GREEN

            if (wavelengthNm < 435f) return Entries[0]; // VIOLET
            if (wavelengthNm < 455f) return Entries[1]; // INDIGO
            if (wavelengthNm < 495f) return Entries[2]; // BLUE
            if (wavelengthNm < 510f) return Entries[3]; // CYAN
            if (wavelengthNm < 570f) return Entries[4]; // GREEN
            if (wavelengthNm < 590f) return Entries[5]; // YELLOW
            if (wavelengthNm < 620f) return Entries[6]; // ORANGE
            return Entries[7];                          // RED
        }

        public static bool TryGetByCode(string code, out OpticalColorEntry entry)
        {
            if (!string.IsNullOrEmpty(code) && IndexByCode.TryGetValue(code.Trim(), out int idx))
            {
                entry = Entries[idx];
                return true;
            }
            entry = default;
            return false;
        }

        public static bool TryGetByLabelVi(string labelVi, out OpticalColorEntry entry)
        {
            if (!string.IsNullOrEmpty(labelVi) && IndexByLabelVi.TryGetValue(labelVi.Trim(), out int idx))
            {
                entry = Entries[idx];
                return true;
            }
            entry = default;
            return false;
        }

        public static string GetLabelVi(string code)
        {
            return TryGetByCode(code, out OpticalColorEntry e) ? e.LabelVi : (code ?? string.Empty);
        }

        private static Dictionary<string, int> BuildIndexByCode()
        {
            var dict = new Dictionary<string, int>(Entries.Length, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Entries.Length; i++)
                dict[Entries[i].Code] = i;
            return dict;
        }

        private static Dictionary<string, int> BuildIndexByLabelVi()
        {
            var dict = new Dictionary<string, int>(Entries.Length, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Entries.Length; i++)
                dict[Entries[i].LabelVi] = i;
            return dict;
        }
    }
}
