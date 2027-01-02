using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// The signs of the features, the same as on the site and in the launcher: paths in a field of 24 by 24 with the holes
/// left out (even-odd). Those that begin with a number are lines of that width.
/// </summary>
internal static class CenterGlyphs
{
    internal const float Field = 24f;

    private static readonly Dictionary<string, string> Paths = new Dictionary<string, string>
    {
        ["find"] = "2.6 M10 4a6 6 0 1 0 0 12a6 6 0 0 0 0-12 M15 15l6 6",
        ["close"] = "2.8 M5 5l14 14 M19 5L5 19",
        ["down"] = "2.8 M5 9l7 7l7-7",
        ["up"] = "2.8 M5 15l7-7l7 7",
        ["back"] = "2.8 M15 5l-7 7l7 7",
        ["move"] = "2.4 M12 3v18 M3 12h18 M9 6l3-3l3 3 M9 18l3 3l3-3 M6 9l-3 3l3 3 M18 9l3 3l-3 3",
        ["check"] = "4 M4 12.5l5 5l11-11.5",
        ["left"] = "3 M19 12H5 M11 6l-6 6l6 6", ["right"] = "3 M5 12h14 M13 6l6 6l-6 6",
        ["chevron-right"] = "M8.2 5.2l2.1-2.1 8.9 8.9-8.9 8.9-2.1-2.1 6.8-6.8z",
        ["rise"] = "3 M12 19V5 M6 11l6-6l6 6", ["fall"] = "3 M12 5v14 M6 13l6 6l6-6",
        ["rare"] = "M12 1L14.96 9.04L23 12L14.96 14.96L12 23L9.04 14.96L1 12L9.04 9.04Z",
        ["minus"] = "3 M5 12h14", ["plus"] = "3 M5 12h14 M12 5v14",
        ["action-assist"] = "M4.6 10h6.8a2.6 2.6 0 0 1 2.6 2.6v6.8a2.6 2.6 0 0 1 -2.6 2.6h-6.8a2.6 2.6 0 0 1 -2.6 -2.6v-6.8a2.6 2.6 0 0 1 2.6 -2.6zM5.4 12.7h1.1a0.7 0.7 0 0 1 0.7 0.7v1.1a0.7 0.7 0 0 1 -0.7 0.7h-1.1a0.7 0.7 0 0 1 -0.7 -0.7v-1.1a0.7 0.7 0 0 1 0.7 -0.7zM9.5 16.8h1.1a0.7 0.7 0 0 1 0.7 0.7v1.1a0.7 0.7 0 0 1 -0.7 0.7h-1.1a0.7 0.7 0 0 1 -0.7 -0.7v-1.1a0.7 0.7 0 0 1 0.7 -0.7z M18 17.4h2.6a1 1 0 0 1 1 1v2.6a1 1 0 0 1 -1 1h-2.6a1 1 0 0 1 -1 -1v-2.6a1 1 0 0 1 1 -1z M18 9.7h2.6a1 1 0 0 1 1 1v2.6a1 1 0 0 1 -1 1h-2.6a1 1 0 0 1 -1 -1v-2.6a1 1 0 0 1 1 -1z M18 2h2.6a1 1 0 0 1 1 1v2.6a1 1 0 0 1 -1 1h-2.6a1 1 0 0 1 -1 -1v-2.6a1 1 0 0 1 1 -1z M10.3 2h2.6a1 1 0 0 1 1 1v2.6a1 1 0 0 1 -1 1h-2.6a1 1 0 0 1 -1 -1v-2.6a1 1 0 0 1 1 -1z",
        ["thinking-time"] = "M12 2a10 10 0 1 0 0 20a10 10 0 0 0 0-20zM12 5a7 7 0 1 1 0 14a7 7 0 0 1 0-14zM10.6 7.4h2.8v4.4l3.2 2.4l-1.7 2.2l-4.3-3.2z",
        ["hand-organizer"] = "M3.2 4h1.4a1.2 1.2 0 0 1 1.2 1.2v13.6a1.2 1.2 0 0 1 -1.2 1.2h-1.4a1.2 1.2 0 0 1 -1.2 -1.2v-13.6a1.2 1.2 0 0 1 1.2 -1.2z M8.4 4h1.4a1.2 1.2 0 0 1 1.2 1.2v13.6a1.2 1.2 0 0 1 -1.2 1.2h-1.4a1.2 1.2 0 0 1 -1.2 -1.2v-13.6a1.2 1.2 0 0 1 1.2 -1.2z M14.4 4h5.6a2 2 0 0 1 2 2v12a2 2 0 0 1 -2 2h-5.6a2 2 0 0 1 -2 -2v-12a2 2 0 0 1 2 -2zM15.2 6.4h1.3a0.6 0.6 0 0 1 0.6 0.6v1.3a0.6 0.6 0 0 1 -0.6 0.6h-1.3a0.6 0.6 0 0 1 -0.6 -0.6v-1.3a0.6 0.6 0 0 1 0.6 -0.6zM17.9 15.1h1.3a0.6 0.6 0 0 1 0.6 0.6v1.3a0.6 0.6 0 0 1 -0.6 0.6h-1.3a0.6 0.6 0 0 1 -0.6 -0.6v-1.3a0.6 0.6 0 0 1 0.6 -0.6z",
        ["landing-threat-count"] = "M11.2 1.8h1.6a1 1 0 0 1 1 1v6a1 1 0 0 1 -1 1h-1.6a1 1 0 0 1 -1 -1v-6a1 1 0 0 1 1 -1z M6.49 9.1Q6 8.6 6.7 8.6L17.3 8.6Q18 8.6 17.51 9.1L12.49 14.3Q12 14.8 11.51 14.3Z M4.4 17.4h15.2a1.4 1.4 0 0 1 1.4 1.4v1.8a1.4 1.4 0 0 1 -1.4 1.4h-15.2a1.4 1.4 0 0 1 -1.4 -1.4v-1.8a1.4 1.4 0 0 1 1.4 -1.4z M2.6 10.4h1.8a0.8 0.8 0 0 1 0.8 0.8v1.8a0.8 0.8 0 0 1 -0.8 0.8h-1.8a0.8 0.8 0 0 1 -0.8 -0.8v-1.8a0.8 0.8 0 0 1 0.8 -0.8z M19.6 10.4h1.8a0.8 0.8 0 0 1 0.8 0.8v1.8a0.8 0.8 0 0 1 -0.8 0.8h-1.8a0.8 0.8 0 0 1 -0.8 -0.8v-1.8a0.8 0.8 0 0 1 0.8 -0.8z",
        ["monster-fork-arrows"] = "M11.4 12.4h1.2a1 1 0 0 1 1 1v7.8a1 1 0 0 1 -1 1h-1.2a1 1 0 0 1 -1 -1v-7.8a1 1 0 0 1 1 -1z M4.9 12.4h14.2a1 1 0 0 1 1 1v1.2a1 1 0 0 1 -1 1h-14.2a1 1 0 0 1 -1 -1v-1.2a1 1 0 0 1 1 -1z M4.9 7.4h1.2a1 1 0 0 1 1 1v6a1 1 0 0 1 -1 1h-1.2a1 1 0 0 1 -1 -1v-6a1 1 0 0 1 1 -1z M17.9 7.4h1.2a1 1 0 0 1 1 1v6a1 1 0 0 1 -1 1h-1.2a1 1 0 0 1 -1 -1v-6a1 1 0 0 1 1 -1z M5.09 2.37Q5.5 1.8 5.91 2.37L9.79 7.83Q10.2 8.4 9.5 8.4L1.5 8.4Q0.8 8.4 1.21 7.83Z M18.09 2.37Q18.5 1.8 18.91 2.37L22.79 7.83Q23.2 8.4 22.5 8.4L14.5 8.4Q13.8 8.4 14.21 7.83Z",
        ["monster-route"] = "M2 3.3Q2 2 3.07 2.74L5.09 4.12Q6.16 4.86 7.46 4.86L9.54 4.86Q10.84 4.86 11.91 4.12L13.93 2.74Q15 2 15 3.3L15 11.7Q15 13 13.7 13L3.3 13Q2 13 2 11.7ZM5.1 7.5h1.47a0.5 0.5 0 0 1 0.5 0.5v1.84a0.5 0.5 0 0 1 -0.5 0.5h-1.47a0.5 0.5 0 0 1 -0.5 -0.5v-1.84a0.5 0.5 0 0 1 0.5 -0.5zM10.43 7.5h1.47a0.5 0.5 0 0 1 0.5 0.5v1.84a0.5 0.5 0 0 1 -0.5 0.5h-1.47a0.5 0.5 0 0 1 -0.5 -0.5v-1.84a0.5 0.5 0 0 1 0.5 -0.5z M7.8 14.4h1.4a0.8 0.8 0 0 1 0.8 0.8v3.6a0.8 0.8 0 0 1 -0.8 0.8h-1.4a0.8 0.8 0 0 1 -0.8 -0.8v-3.6a0.8 0.8 0 0 1 0.8 -0.8z M7.8 16.7h7a0.8 0.8 0 0 1 0.8 0.8v1.4a0.8 0.8 0 0 1 -0.8 0.8h-7a0.8 0.8 0 0 1 -0.8 -0.8v-1.4a0.8 0.8 0 0 1 0.8 -0.8z M14.4 14.1Q14.4 13.4 14.98 13.79L21.02 17.81Q21.6 18.2 21.02 18.59L14.98 22.61Q14.4 23 14.4 22.3Z",
        ["monster-status"] = "M3.3 1.8h17.4a1.3 1.3 0 0 1 1.3 1.3v1.8a1.3 1.3 0 0 1 -1.3 1.3h-17.4a1.3 1.3 0 0 1 -1.3 -1.3v-1.8a1.3 1.3 0 0 1 1.3 -1.3zM14.8 3.2h5.4a0.4 0.4 0 0 1 0.4 0.4v0.8a0.4 0.4 0 0 1 -0.4 0.4h-5.4a0.4 0.4 0 0 1 -0.4 -0.4v-0.8a0.4 0.4 0 0 1 0.4 -0.4z M4.4 9.5Q4.4 8.2 5.45 8.97L8.22 11.02Q9.26 11.79 10.56 11.79L13.44 11.79Q14.74 11.79 15.78 11.02L18.55 8.97Q19.6 8.2 19.6 9.5L19.6 20.7Q19.6 22 18.3 22L5.7 22Q4.4 22 4.4 20.7ZM7.94 15.1h1.89a0.5 0.5 0 0 1 0.5 0.5v2.32a0.5 0.5 0 0 1 -0.5 0.5h-1.89a0.5 0.5 0 0 1 -0.5 -0.5v-2.32a0.5 0.5 0 0 1 0.5 -0.5zM14.17 15.1h1.89a0.5 0.5 0 0 1 0.5 0.5v2.32a0.5 0.5 0 0 1 -0.5 0.5h-1.89a0.5 0.5 0 0 1 -0.5 -0.5v-2.32a0.5 0.5 0 0 1 0.5 -0.5z",
        ["chip-price"] = "M3.6 5.6h9.6Q14 5.6 14.6 6.2L21.2 11.2Q22 12 21.2 12.8L14.6 17.8Q14 18.4 13.2 18.4H3.6A1.6 1.6 0 0 1 2 16.8V7.2A1.6 1.6 0 0 1 3.6 5.6ZM16.4 10.3a1.7 1.7 0 1 0 0 3.4a1.7 1.7 0 0 0 0-3.4zM8 8.3L4.6 12L8 15.7L11.4 12z",
        ["mutator-aid"] = "M3 2h4v3.2L21 14.6V22h-4v-5.2L3 7.4zM17 2h4v5.4l-5.6 3.8-3.5-2.4L17 5.2zM3 22v-7.4l5.6-3.8 3.5 2.4L7 16.8V22zM9 2h6v2.4H9zM9 19.6h6V22H9z",
        ["event-spawn-preview"] = "M1.8 8.7Q1.8 7.4 2.81 8.22L5.4 10.32Q6.41 11.14 7.71 11.14L10.29 11.14Q11.59 11.14 12.6 10.32L15.19 8.22Q16.2 7.4 16.2 8.7L16.2 20.5Q16.2 21.8 14.9 21.8L3.1 21.8Q1.8 21.8 1.8 20.5ZM5.18 14.6h1.74a0.5 0.5 0 0 1 0.5 0.5v2.15a0.5 0.5 0 0 1 -0.5 0.5h-1.74a0.5 0.5 0 0 1 -0.5 -0.5v-2.15a0.5 0.5 0 0 1 0.5 -0.5zM11.08 14.6h1.74a0.5 0.5 0 0 1 0.5 0.5v2.15a0.5 0.5 0 0 1 -0.5 0.5h-1.74a0.5 0.5 0 0 1 -0.5 -0.5v-2.15a0.5 0.5 0 0 1 0.5 -0.5z M19.6 2.2h1.4a1.2 1.2 0 0 1 1.2 1.2v7.2a1.2 1.2 0 0 1 -1.2 1.2h-1.4a1.2 1.2 0 0 1 -1.2 -1.2v-7.2a1.2 1.2 0 0 1 1.2 -1.2z M19.6 14h1.4a1.2 1.2 0 0 1 1.2 1.2v1.4a1.2 1.2 0 0 1 -1.2 1.2h-1.4a1.2 1.2 0 0 1 -1.2 -1.2v-1.4a1.2 1.2 0 0 1 1.2 -1.2z",
        ["defense-hint"] = "M12 2 20.4 4.8Q21 5 21 5.7V11.2C21 16.6 17.3 20.6 12 22 6.7 20.6 3 16.6 3 11.2V5.7Q3 5 3.6 4.8ZM12 4.8 18.5 7V11.2C18.5 15.2 15.9 18.1 12 19.4Z",
        ["combat-card-points"] = "M6.6 2h10.8a2.6 2.6 0 0 1 2.6 2.6v14.8a2.6 2.6 0 0 1 -2.6 2.6h-10.8a2.6 2.6 0 0 1 -2.6 -2.6v-14.8a2.6 2.6 0 0 1 2.6 -2.6zM7.7 5.4h1.6a0.7 0.7 0 0 1 0.7 0.7v1.6a0.7 0.7 0 0 1 -0.7 0.7h-1.6a0.7 0.7 0 0 1 -0.7 -0.7v-1.6a0.7 0.7 0 0 1 0.7 -0.7zM14.7 5.4h1.6a0.7 0.7 0 0 1 0.7 0.7v1.6a0.7 0.7 0 0 1 -0.7 0.7h-1.6a0.7 0.7 0 0 1 -0.7 -0.7v-1.6a0.7 0.7 0 0 1 0.7 -0.7zM11.2 10.5h1.6a0.7 0.7 0 0 1 0.7 0.7v1.6a0.7 0.7 0 0 1 -0.7 0.7h-1.6a0.7 0.7 0 0 1 -0.7 -0.7v-1.6a0.7 0.7 0 0 1 0.7 -0.7zM7.7 15.6h1.6a0.7 0.7 0 0 1 0.7 0.7v1.6a0.7 0.7 0 0 1 -0.7 0.7h-1.6a0.7 0.7 0 0 1 -0.7 -0.7v-1.6a0.7 0.7 0 0 1 0.7 -0.7zM14.7 15.6h1.6a0.7 0.7 0 0 1 0.7 0.7v1.6a0.7 0.7 0 0 1 -0.7 0.7h-1.6a0.7 0.7 0 0 1 -0.7 -0.7v-1.6a0.7 0.7 0 0 1 0.7 -0.7z",
        ["combat-detail-hud"] = "M12 2 20.4 4.8Q21 5 21 5.7V11.2C21 16.6 17.3 20.6 12 22 6.7 20.6 3 16.6 3 11.2V5.7Q3 5 3.6 4.8ZM11.91 7.23Q12 7 12.09 7.23L13.18 9.9Q13.27 10.13 13.5 10.22L16.17 11.31Q16.4 11.4 16.17 11.49L13.5 12.58Q13.27 12.67 13.18 12.9L12.09 15.57Q12 15.8 11.91 15.57L10.82 12.9Q10.73 12.67 10.5 12.58L7.83 11.49Q7.6 11.4 7.83 11.31L10.5 10.22Q10.73 10.13 10.82 9.9Z",
        ["knockback-preview"] = "M14.95 2.45Q15.8 1.6 16.65 2.45L21.55 7.35Q22.4 8.2 21.55 9.05L16.65 13.95Q15.8 14.8 14.95 13.95L10.05 9.05Q9.2 8.2 10.05 7.35Z M7.73 13.17Q8.3 12.6 8.87 13.17L10.83 15.13Q11.4 15.7 10.83 16.27L8.87 18.23Q8.3 18.8 7.73 18.23L5.77 16.27Q5.2 15.7 5.77 15.13Z M2.98 18.92Q3.4 18.5 3.82 18.92L5.08 20.18Q5.5 20.6 5.08 21.02L3.82 22.28Q3.4 22.7 2.98 22.28L1.72 21.02Q1.3 20.6 1.72 20.18Z",
        ["megath-damage"] = "M11.75 1.74Q12 1.2 12.25 1.74L14.12 5.73Q14.37 6.27 14.94 6.07L19.07 4.57Q19.64 4.36 19.43 4.93L17.93 9.06Q17.73 9.63 18.27 9.88L22.26 11.75Q22.8 12 22.26 12.25L18.27 14.12Q17.73 14.37 17.93 14.94L19.43 19.07Q19.64 19.64 19.07 19.43L14.94 17.93Q14.37 17.73 14.12 18.27L12.25 22.26Q12 22.8 11.75 22.26L9.88 18.27Q9.63 17.73 9.06 17.93L4.93 19.43Q4.36 19.64 4.57 19.07L6.07 14.94Q6.27 14.37 5.73 14.12L1.74 12.25Q1.2 12 1.74 11.75L5.73 9.88Q6.27 9.63 6.07 9.06L4.57 4.93Q4.36 4.36 4.93 4.57L9.06 6.07Q9.63 6.27 9.88 5.73ZM10.9 9.9h2.2a1 1 0 0 1 1 1v2.2a1 1 0 0 1 -1 1h-2.2a1 1 0 0 1 -1 -1v-2.2a1 1 0 0 1 1 -1z",
        ["hand-monitor"] = "M6.6 2h10.8a2.6 2.6 0 0 1 2.6 2.6v14.8a2.6 2.6 0 0 1 -2.6 2.6h-10.8a2.6 2.6 0 0 1 -2.6 -2.6v-14.8a2.6 2.6 0 0 1 2.6 -2.6zM6.2 12C8.4 8.2 15.6 8.2 17.8 12 15.6 15.8 8.4 15.8 6.2 12ZM11.2 10.4h1.6a0.8 0.8 0 0 1 0.8 0.8v1.6a0.8 0.8 0 0 1 -0.8 0.8h-1.6a0.8 0.8 0 0 1 -0.8 -0.8v-1.6a0.8 0.8 0 0 1 0.8 -0.8z",
        ["player-combat-hud"] = "M4 2h16a1 1 0 0 1 1 1v1.2a1 1 0 0 1 -1 1h-16a1 1 0 0 1 -1 -1v-1.2a1 1 0 0 1 1 -1z M3.8 6.6h8.9a0.8 0.8 0 0 1 0.8 0.8v0.8a0.8 0.8 0 0 1 -0.8 0.8h-8.9a0.8 0.8 0 0 1 -0.8 -0.8v-0.8a0.8 0.8 0 0 1 0.8 -0.8z M11 10.6h2a2 2 0 0 1 2 2v2a2 2 0 0 1 -2 2h-2a2 2 0 0 1 -2 -2v-2a2 2 0 0 1 2 -2z M4 22v-0.8a3.4 3.4 0 0 1 3.4 -3.4h9.2a3.4 3.4 0 0 1 3.4 3.4v0.8z",
        ["player-star-buffs"] = "M10.09 4.54Q10.4 3.8 10.71 4.54L12.61 8.99Q12.93 9.72 13.72 9.79L18.54 10.22Q19.34 10.3 18.74 10.82L15.09 14Q14.49 14.53 14.67 15.31L15.75 20.02Q15.93 20.8 15.24 20.39L11.09 17.91Q10.4 17.5 9.71 17.91L5.56 20.39Q4.87 20.8 5.05 20.02L6.13 15.31Q6.31 14.53 5.71 14L2.06 10.82Q1.46 10.3 2.26 10.22L7.08 9.79Q7.87 9.72 8.19 8.99Z M18.4 1.8h1.3a0.6 0.6 0 0 1 0.6 0.6v5.9a0.6 0.6 0 0 1 -0.6 0.6h-1.3a0.6 0.6 0 0 1 -0.6 -0.6v-5.9a0.6 0.6 0 0 1 0.6 -0.6z M16.1 4.1h5.9a0.6 0.6 0 0 1 0.6 0.6v1.3a0.6 0.6 0 0 1 -0.6 0.6h-5.9a0.6 0.6 0 0 1 -0.6 -0.6v-1.3a0.6 0.6 0 0 1 0.6 -0.6z",
        ["battle-stats"] = "M4.2 13h2.6a1.2 1.2 0 0 1 1.2 1.2v6.6a1.2 1.2 0 0 1 -1.2 1.2h-2.6a1.2 1.2 0 0 1 -1.2 -1.2v-6.6a1.2 1.2 0 0 1 1.2 -1.2z M10.7 2.5h2.6a1.2 1.2 0 0 1 1.2 1.2v17.1a1.2 1.2 0 0 1 -1.2 1.2h-2.6a1.2 1.2 0 0 1 -1.2 -1.2v-17.1a1.2 1.2 0 0 1 1.2 -1.2z M17.2 8h2.6a1.2 1.2 0 0 1 1.2 1.2v11.6a1.2 1.2 0 0 1 -1.2 1.2h-2.6a1.2 1.2 0 0 1 -1.2 -1.2v-11.6a1.2 1.2 0 0 1 1.2 -1.2z",
        ["shop-tracker"] = "M4.32 3.04Q4.6 2.4 5.3 2.4L18.7 2.4Q19.4 2.4 19.68 3.04L21.52 7.16Q21.8 7.8 21.1 7.8L2.9 7.8Q2.2 7.8 2.48 7.16Z M2 8.9h6v1.7a3 3 0 0 1-6 0Z M9 8.9h6v1.7a3 3 0 0 1-6 0Z M16 8.9h6v1.7a3 3 0 0 1-6 0Z M4 15.4h16v5.4a1.2 1.2 0 0 1-1.2 1.2H5.2A1.2 1.2 0 0 1 4 20.8ZM10 17.4h4V22h-4Z",
        ["chip-tracker"] = "M14.42 2.3A10 10 0 0 1 21.7 9.58L18.5 10.38A6.7 6.7 0 0 0 13.62 5.5Z M21.7 14.42A10 10 0 0 1 14.42 21.7L13.62 18.5A6.7 6.7 0 0 0 18.5 13.62Z M9.58 21.7A10 10 0 0 1 2.3 14.42L5.5 13.62A6.7 6.7 0 0 0 10.38 18.5Z M2.3 9.58A10 10 0 0 1 9.58 2.3L10.38 5.5A6.7 6.7 0 0 0 5.5 10.38Z M11.29 8.11Q12 7.4 12.71 8.11L15.89 11.29Q16.6 12 15.89 12.71L12.71 15.89Q12 16.6 11.29 15.89L8.11 12.71Q7.4 12 8.11 11.29Z",
        ["skill-choice-showcase"] = "M3.4 7.6h2.2a1.4 1.4 0 0 1 1.4 1.4v9.6a1.4 1.4 0 0 1 -1.4 1.4h-2.2a1.4 1.4 0 0 1 -1.4 -1.4v-9.6a1.4 1.4 0 0 1 1.4 -1.4z M18.4 7.6h2.2a1.4 1.4 0 0 1 1.4 1.4v9.6a1.4 1.4 0 0 1 -1.4 1.4h-2.2a1.4 1.4 0 0 1 -1.4 -1.4v-9.6a1.4 1.4 0 0 1 1.4 -1.4z M10 2.6h4a1.8 1.8 0 0 1 1.8 1.8v15.2a1.8 1.8 0 0 1 -1.8 1.8h-4a1.8 1.8 0 0 1 -1.8 -1.8v-15.2a1.8 1.8 0 0 1 1.8 -1.8zM11.93 9.19Q12 9 12.07 9.19L12.71 11.03Q12.78 11.22 12.97 11.29L14.81 11.93Q15 12 14.81 12.07L12.97 12.71Q12.78 12.78 12.71 12.97L12.07 14.81Q12 15 11.93 14.81L11.29 12.97Q11.22 12.78 11.03 12.71L9.19 12.07Q9 12 9.19 11.93L11.03 11.29Q11.22 11.22 11.29 11.03Z",
        ["party-detector"] = "M5.9 3.6h2a1.9 1.9 0 0 1 1.9 1.9v2a1.9 1.9 0 0 1 -1.9 1.9h-2a1.9 1.9 0 0 1 -1.9 -1.9v-2a1.9 1.9 0 0 1 1.9 -1.9z M16.1 3.6h2a1.9 1.9 0 0 1 1.9 1.9v2a1.9 1.9 0 0 1 -1.9 1.9h-2a1.9 1.9 0 0 1 -1.9 -1.9v-2a1.9 1.9 0 0 1 1.9 -1.9z M2 20.4v-5a4 4 0 0 1 4-4h1.8a4 4 0 0 1 4.2 2.6 4 4 0 0 1 4.2-2.6H18a4 4 0 0 1 4 4v5Z",
        ["battle-profile"] = "M3.8 4h16.4a2.2 2.2 0 0 1 2.2 2.2v11.6a2.2 2.2 0 0 1 -2.2 2.2h-16.4a2.2 2.2 0 0 1 -2.2 -2.2v-11.6a2.2 2.2 0 0 1 2.2 -2.2zM7.6 8.2a2.1 2.1 0 1 0 0 4.2a2.1 2.1 0 0 0 0-4.2zM4.6 16.8v-1.2a2.2 2.2 0 0 1 2.2 -2.2h1.6a2.2 2.2 0 0 1 2.2 2.2v1.2zM13.2 8.8h5.6a0.8 0.8 0 0 1 0.8 0.8v0.8a0.8 0.8 0 0 1 -0.8 0.8h-5.6a0.8 0.8 0 0 1 -0.8 -0.8v-0.8a0.8 0.8 0 0 1 0.8 -0.8zM13.2 13h4.2a0.8 0.8 0 0 1 0.8 0.8v0.8a0.8 0.8 0 0 1 -0.8 0.8h-4.2a0.8 0.8 0 0 1 -0.8 -0.8v-0.8a0.8 0.8 0 0 1 0.8 -0.8z",
        ["auto-skip"] = "M3 4l8 6.2V4l8 6.2V4h3v16h-3v-6.2L11 20v-6.2L3 20z",
        ["auto-thanks"] = "M4.5 3h15A2.5 2.5 0 0 1 22 5.5V15a2.5 2.5 0 0 1-2.5 2.5H12.2L7.6 21.6Q6.5 22.5 6.5 21.2V17.5h-2A2.5 2.5 0 0 1 2 15V5.5A2.5 2.5 0 0 1 4.5 3ZM12 14.6 8 10.5A2.45 2.45 0 0 1 11.5 7L12 7.5 12.5 7A2.45 2.45 0 0 1 16 10.5Z",
        ["quick-phrases"] = "M4.5 3h15A2.5 2.5 0 0 1 22 5.5V15a2.5 2.5 0 0 1-2.5 2.5H12.2L7.6 21.6Q6.5 22.5 6.5 21.2V17.5h-2A2.5 2.5 0 0 1 2 15V5.5A2.5 2.5 0 0 1 4.5 3ZM13.2 4.6L8 11H11.2L10.4 15.6L16 9H12.6Z",
        ["friend-chat"] = "M4.5 3h15A2.5 2.5 0 0 1 22 5.5V15a2.5 2.5 0 0 1-2.5 2.5H12.2L7.6 21.6Q6.5 22.5 6.5 21.2V17.5h-2A2.5 2.5 0 0 1 2 15V5.5A2.5 2.5 0 0 1 4.5 3ZM6.7 8.9h1.4a0.7 0.7 0 0 1 0.7 0.7v1.4a0.7 0.7 0 0 1 -0.7 0.7h-1.4a0.7 0.7 0 0 1 -0.7 -0.7v-1.4a0.7 0.7 0 0 1 0.7 -0.7zM11.3 8.9h1.4a0.7 0.7 0 0 1 0.7 0.7v1.4a0.7 0.7 0 0 1 -0.7 0.7h-1.4a0.7 0.7 0 0 1 -0.7 -0.7v-1.4a0.7 0.7 0 0 1 0.7 -0.7zM15.9 8.9h1.4a0.7 0.7 0 0 1 0.7 0.7v1.4a0.7 0.7 0 0 1 -0.7 0.7h-1.4a0.7 0.7 0 0 1 -0.7 -0.7v-1.4a0.7 0.7 0 0 1 0.7 -0.7z",
        ["auto-praise"] = "M3.2 10.4h1.6a1.2 1.2 0 0 1 1.2 1.2v8.8a1.2 1.2 0 0 1 -1.2 1.2h-1.6a1.2 1.2 0 0 1 -1.2 -1.2v-8.8a1.2 1.2 0 0 1 1.2 -1.2z M7.6 20.6V11.3Q7.6 11 7.8 10.6L11.2 3.2Q11.5 2.5 12.3 2.6 14.9 3.1 14.7 6L14.3 9.4h5.1a2.4 2.4 0 0 1 2.4 2.8L20.5 19.4a2.6 2.6 0 0 1-2.6 2.2H8.6a1 1 0 0 1-1-1Z",
        ["auto-screenshot"] = "M2 8.2V4.6A2.6 2.6 0 0 1 4.6 2H8.2V4.6H5.4Q4.6 4.6 4.6 5.4V8.2Z M22 8.2V4.6A2.6 2.6 0 0 0 19.4 2H15.8V4.6h2.8Q19.4 4.6 19.4 5.4V8.2Z M2 15.8v3.6A2.6 2.6 0 0 0 4.6 22H8.2V19.4H5.4Q4.6 19.4 4.6 18.6V15.8Z M22 15.8v3.6A2.6 2.6 0 0 1 19.4 22H15.8V19.4h2.8q.8 0 .8-.8V15.8Z M9.4 7.6h5.2a1.8 1.8 0 0 1 1.8 1.8v5.2a1.8 1.8 0 0 1 -1.8 1.8h-5.2a1.8 1.8 0 0 1 -1.8 -1.8v-5.2a1.8 1.8 0 0 1 1.8 -1.8z",
        ["lazy-helper"] = "M10.81 5.23Q11.5 5.8 10.6 5.8L6.1 5.8Q5.2 5.8 5.45 4.93L6.15 2.47Q6.4 1.6 7.09 2.17Z M13.19 5.23Q12.5 5.8 13.4 5.8L17.9 5.8Q18.8 5.8 18.55 4.93L17.85 2.47Q17.6 1.6 16.91 2.17Z M3.1 6.8h17.8a1.1 1.1 0 0 1 1.1 1.1v2.2a1.1 1.1 0 0 1 -1.1 1.1h-17.8a1.1 1.1 0 0 1 -1.1 -1.1v-2.2a1.1 1.1 0 0 1 1.1 -1.1z M4.7 12.6h5.2a1.2 1.2 0 0 1 1.2 1.2v7a1.2 1.2 0 0 1 -1.2 1.2h-5.2a1.2 1.2 0 0 1 -1.2 -1.2v-7a1.2 1.2 0 0 1 1.2 -1.2z M14.1 12.6h5.2a1.2 1.2 0 0 1 1.2 1.2v7a1.2 1.2 0 0 1 -1.2 1.2h-5.2a1.2 1.2 0 0 1 -1.2 -1.2v-7a1.2 1.2 0 0 1 1.2 -1.2z",
        ["popup-skip-boost"] = "M2 4h13v3H5v9H2zM7 9h15v12H7zM11.6 11.6l-1.6 1.6l1.9 1.8l-1.9 1.8l1.6 1.6l2.9-1.9l2.9 1.9l1.6-1.6l-1.9-1.8l1.9-1.8l-1.6-1.6l-2.9 1.9z",
        ["action-guard"] = "M5 1.8h14a1 1 0 0 1 1 1v1.2a1 1 0 0 1 -1 1h-14a1 1 0 0 1 -1 -1v-1.2a1 1 0 0 1 1 -1z M5 19h14a1 1 0 0 1 1 1v1.2a1 1 0 0 1 -1 1h-14a1 1 0 0 1 -1 -1v-1.2a1 1 0 0 1 1 -1z M6.37 6.97Q5.8 6.4 6.6 6.4L17.4 6.4Q18.2 6.4 17.63 6.97L12.57 12.03Q12 12.6 11.43 12.03Z M11.43 11.97Q12 11.4 12.57 11.97L17.63 17.03Q18.2 17.6 17.4 17.6L6.6 17.6Q5.8 17.6 6.37 17.03Z",
        ["credit-guard"] = "M11.14 1.52Q12 1 12.86 1.52L13.86 2.12Q14.72 2.64 15.69 2.88L16.83 3.16Q17.8 3.4 18.04 4.37L18.32 5.51Q18.56 6.48 19.08 7.34L19.68 8.34Q20.2 9.2 19.68 10.06L19.08 11.06Q18.56 11.92 18.32 12.89L18.04 14.03Q17.8 15 16.83 15.24L15.69 15.52Q14.72 15.76 13.86 16.28L12.86 16.88Q12 17.4 11.14 16.88L10.14 16.28Q9.28 15.76 8.31 15.52L7.17 15.24Q6.2 15 5.96 14.03L5.68 12.89Q5.44 11.92 4.92 11.06L4.32 10.06Q3.8 9.2 4.32 8.34L4.92 7.34Q5.44 6.48 5.68 5.51L5.96 4.37Q6.2 3.4 7.17 3.16L8.31 2.88Q9.28 2.64 10.14 2.12ZM7.81 9.51Q7.6 9.3 7.81 9.09L9.19 7.71Q9.4 7.5 9.61 7.71L10.99 9.09Q11.2 9.3 11.41 9.09L14.49 6.01Q14.7 5.8 14.91 6.01L16.29 7.39Q16.5 7.6 16.29 7.81L11.41 12.69Q11.2 12.9 10.99 12.69Z M6.8 17.2Q6.8 16.6 7.4 16.6L16.6 16.6Q17.2 16.6 17.2 17.2L17.2 22Q17.2 22.6 16.67 22.32L12.53 20.08Q12 19.8 11.47 20.08L7.33 22.32Q6.8 22.6 6.8 22Z",
        ["friend-watch"] = "M1.2 12.9Q.7 12 1.2 11.1C5 2.8 19 2.8 22.8 11.1Q23.3 12 22.8 12.9C19 21.2 5 21.2 1.2 12.9ZM11.2 6.6h1.6a1.5 1.5 0 0 1 1.5 1.5v1.6a1.5 1.5 0 0 1 -1.5 1.5h-1.6a1.5 1.5 0 0 1 -1.5 -1.5v-1.6a1.5 1.5 0 0 1 1.5 -1.5zM7.4 16.8v-2a2.6 2.6 0 0 1 2.6 -2.6h4a2.6 2.6 0 0 1 2.6 2.6v2z",
        ["room-record-helper"] = "M12 2L1.5 11H5v10h5v-6h4v6h5V11h3.5z",
        ["select-map-name"] = "M2 5.3Q2 4.6 2.65 4.34L7.35 2.46Q8 2.2 8 2.9L8 18.7Q8 19.4 7.35 19.66L2.65 21.54Q2 21.8 2 21.1Z M9 2.9Q9 2.2 9.65 2.46L14.35 4.34Q15 4.6 15 5.3L15 21.1Q15 21.8 14.35 21.54L9.65 19.66Q9 19.4 9 18.7Z M16 5.3Q16 4.6 16.65 4.34L21.35 2.46Q22 2.2 22 2.9L22 18.7Q22 19.4 21.35 19.66L16.65 21.54Q16 21.8 16 21.1Z",
        ["game-speed"] = "M2.6 4.8Q2.6 3.8 3.34 4.47L10.86 11.33Q11.6 12 10.86 12.67L3.34 19.53Q2.6 20.2 2.6 19.2Z M12.6 4.8Q12.6 3.8 13.34 4.47L20.86 11.33Q21.6 12 20.86 12.67L13.34 19.53Q12.6 20.2 12.6 19.2Z",
        ["bring-to-front"] = "M6.8 3.3Q6.8 2.6 7.5 2.6L21.3 2.6Q22 2.6 22 3.3L22 15.7Q22 16.4 21.3 16.4L19.5 16.4Q18.8 16.4 18.8 15.7L18.8 6.5Q18.8 5.8 18.1 5.8L7.5 5.8Q6.8 5.8 6.8 5.1Z M3.4 8.2h11.8a1.4 1.4 0 0 1 1.4 1.4v10.4a1.4 1.4 0 0 1 -1.4 1.4h-11.8a1.4 1.4 0 0 1 -1.4 -1.4v-10.4a1.4 1.4 0 0 1 1.4 -1.4zM9.02 10.69Q9.3 10.4 9.58 10.69L13.42 14.61Q13.7 14.9 13.3 14.9L11.3 14.9Q10.9 14.9 10.9 15.3L10.9 18.5Q10.9 18.9 10.5 18.9L8.1 18.9Q7.7 18.9 7.7 18.5L7.7 15.3Q7.7 14.9 7.3 14.9L5.3 14.9Q4.9 14.9 5.18 14.61Z",
        ["skip-animation"] = "M2.2 5.4Q2.2 4.4 2.94 5.08L9.66 11.32Q10.4 12 9.66 12.68L2.94 18.92Q2.2 19.6 2.2 18.6Z M10.2 5.4Q10.2 4.4 10.94 5.08L17.66 11.32Q18.4 12 17.66 12.68L10.94 18.92Q10.2 19.6 10.2 18.6Z M19.6 4.4h1.2a1 1 0 0 1 1 1v13.2a1 1 0 0 1 -1 1h-1.2a1 1 0 0 1 -1 -1v-13.2a1 1 0 0 1 1 -1z",
        ["free-camera"] = "M4.6 5.6h7.8a2.6 2.6 0 0 1 2.6 2.6v7.6a2.6 2.6 0 0 1 -2.6 2.6h-7.8a2.6 2.6 0 0 1 -2.6 -2.6v-7.6a2.6 2.6 0 0 1 2.6 -2.6zM5.4 8.2h1.4a0.8 0.8 0 0 1 0.8 0.8v1.4a0.8 0.8 0 0 1 -0.8 0.8h-1.4a0.8 0.8 0 0 1 -0.8 -0.8v-1.4a0.8 0.8 0 0 1 0.8 -0.8z M16.4 10.7Q16.4 9.8 17.15 9.31L21.45 6.49Q22.2 6 22.2 6.9L22.2 17.1Q22.2 18 21.45 17.51L17.15 14.69Q16.4 14.2 16.4 13.3Z",
        ["fps-unlock"] = "M2.6 17.42A10 10 0 1 1 21.4 17.42L18.39 16.33A6.8 6.8 0 1 0 5.61 16.33Z M11.67 13.97Q12 13.6 12.32 13.22L17.08 7.58Q17.4 7.2 17.2 7.66L14 14.94Q13.8 15.4 13.3 15.4L10.9 15.4Q10.4 15.4 10.73 15.03Z M9.1 18.4h5.8a0.9 0.9 0 0 1 0.9 0.9v1a0.9 0.9 0 0 1 -0.9 0.9h-5.8a0.9 0.9 0 0 1 -0.9 -0.9v-1a0.9 0.9 0 0 1 0.9 -0.9z",
        ["voice-subtitle"] = "M4.5 3h15A2.5 2.5 0 0 1 22 5.5V15a2.5 2.5 0 0 1-2.5 2.5H12.2L7.6 21.6Q6.5 22.5 6.5 21.2V17.5h-2A2.5 2.5 0 0 1 2 15V5.5A2.5 2.5 0 0 1 4.5 3ZM6.2 6.8h11.6a0.7 0.7 0 0 1 0.7 0.7v1a0.7 0.7 0 0 1 -0.7 0.7h-11.6a0.7 0.7 0 0 1 -0.7 -0.7v-1a0.7 0.7 0 0 1 0.7 -0.7zM6.2 11.1h7.8a0.7 0.7 0 0 1 0.7 0.7v1a0.7 0.7 0 0 1 -0.7 0.7h-7.8a0.7 0.7 0 0 1 -0.7 -0.7v-1a0.7 0.7 0 0 1 0.7 -0.7z",
        ["hero-tools"] = "M9.5 6.2a4 4 0 1 0 0 8a4 4 0 0 0 0-8z M2 22v-1.6a5 5 0 0 1 5 -5h5a5 5 0 0 1 5 5v1.6z M18 1.6L19.4 5.2L23 6.6L19.4 8L18 11.6L16.6 8L13 6.6L16.6 5.2z",
        ["mission-panel"] = "M5.6 2h12.8a2.6 2.6 0 0 1 2.6 2.6v14.8a2.6 2.6 0 0 1 -2.6 2.6h-12.8a2.6 2.6 0 0 1 -2.6 -2.6v-14.8a2.6 2.6 0 0 1 2.6 -2.6zM6.61 8.91Q6.4 8.7 6.61 8.49L8.29 6.81Q8.5 6.6 8.71 6.81L10.69 8.79Q10.9 9 11.11 8.79L15.29 4.61Q15.5 4.4 15.71 4.61L17.39 6.29Q17.6 6.5 17.39 6.71L11.11 12.99Q10.9 13.2 10.69 12.99ZM6.3 15.4h2a0.7 0.7 0 0 1 0.7 0.7v2a0.7 0.7 0 0 1 -0.7 0.7h-2a0.7 0.7 0 0 1 -0.7 -0.7v-2a0.7 0.7 0 0 1 0.7 -0.7zM11 15.4h2a0.7 0.7 0 0 1 0.7 0.7v2a0.7 0.7 0 0 1 -0.7 0.7h-2a0.7 0.7 0 0 1 -0.7 -0.7v-2a0.7 0.7 0 0 1 0.7 -0.7zM15.7 15.4h2a0.7 0.7 0 0 1 0.7 0.7v2a0.7 0.7 0 0 1 -0.7 0.7h-2a0.7 0.7 0 0 1 -0.7 -0.7v-2a0.7 0.7 0 0 1 0.7 -0.7z",
        ["color-nickname"] = "M4.2 3.4h15.6a2.2 2.2 0 0 1 2.2 2.2v5.6a2.2 2.2 0 0 1 -2.2 2.2h-15.6a2.2 2.2 0 0 1 -2.2 -2.2v-5.6a2.2 2.2 0 0 1 2.2 -2.2zM5.6 7h4.2a0.6 0.6 0 0 1 0.6 0.6v1.6a0.6 0.6 0 0 1 -0.6 0.6h-4.2a0.6 0.6 0 0 1 -0.6 -0.6v-1.6a0.6 0.6 0 0 1 0.6 -0.6zM12.6 7h5.8a0.6 0.6 0 0 1 0.6 0.6v1.6a0.6 0.6 0 0 1 -0.6 0.6h-5.8a0.6 0.6 0 0 1 -0.6 -0.6v-1.6a0.6 0.6 0 0 1 0.6 -0.6z M3.2 16h3.2a1.2 1.2 0 0 1 1.2 1.2v2.6a1.2 1.2 0 0 1 -1.2 1.2h-3.2a1.2 1.2 0 0 1 -1.2 -1.2v-2.6a1.2 1.2 0 0 1 1.2 -1.2z M10.4 16h3.2a1.2 1.2 0 0 1 1.2 1.2v2.6a1.2 1.2 0 0 1 -1.2 1.2h-3.2a1.2 1.2 0 0 1 -1.2 -1.2v-2.6a1.2 1.2 0 0 1 1.2 -1.2zM11.4 17.6h1.2a0.4 0.4 0 0 1 0.4 0.4v1a0.4 0.4 0 0 1 -0.4 0.4h-1.2a0.4 0.4 0 0 1 -0.4 -0.4v-1a0.4 0.4 0 0 1 0.4 -0.4z M17.6 16h3.2a1.2 1.2 0 0 1 1.2 1.2v2.6a1.2 1.2 0 0 1 -1.2 1.2h-3.2a1.2 1.2 0 0 1 -1.2 -1.2v-2.6a1.2 1.2 0 0 1 1.2 -1.2zM18.2 17.4h2a0.4 0.4 0 0 1 0.4 0.4v1.4a0.4 0.4 0 0 1 -0.4 0.4h-2a0.4 0.4 0 0 1 -0.4 -0.4v-1.4a0.4 0.4 0 0 1 0.4 -0.4z",
        ["lobby-background"] = "M4.6 3.5h14.8a2.6 2.6 0 0 1 2.6 2.6v11.8a2.6 2.6 0 0 1 -2.6 2.6h-14.8a2.6 2.6 0 0 1 -2.6 -2.6v-11.8a2.6 2.6 0 0 1 2.6 -2.6zM5.3 5.9h13.4a0.9 0.9 0 0 1 0.9 0.9v10.4a0.9 0.9 0 0 1 -0.9 0.9h-13.4a0.9 0.9 0 0 1 -0.9 -0.9v-10.4a0.9 0.9 0 0 1 0.9 -0.9zM5.2 17.7Q4.8 17.7 5.02 17.37L9.38 10.73Q9.6 10.4 9.84 10.72L12.76 14.48Q13 14.8 13.26 14.5L14.64 12.9Q14.9 12.6 15.16 12.91L18.94 17.39Q19.2 17.7 18.8 17.7Z M15.4 7.5h1.4a0.8 0.8 0 0 1 0.8 0.8v1.4a0.8 0.8 0 0 1 -0.8 0.8h-1.4a0.8 0.8 0 0 1 -0.8 -0.8v-1.4a0.8 0.8 0 0 1 0.8 -0.8z",
        ["portrait-choice"] = "M5.4 2h8.8a2.4 2.4 0 0 1 2.2 1.5h-7a3.4 3.4 0 0 0 -3.4 3.4v11.1h-.6a2.4 2.4 0 0 1 -2.4 -2.4v-11.2a2.4 2.4 0 0 1 2.4 -2.4z M10 5h8.6a2.4 2.4 0 0 1 2.4 2.4v12.2a2.4 2.4 0 0 1 -2.4 2.4h-8.6a2.4 2.4 0 0 1 -2.4 -2.4v-12.2a2.4 2.4 0 0 1 2.4 -2.4z M13.4 8.2h1.8a1.7 1.7 0 0 1 1.7 1.7v1.8a1.7 1.7 0 0 1 -1.7 1.7h-1.8a1.7 1.7 0 0 1 -1.7 -1.7v-1.8a1.7 1.7 0 0 1 1.7 -1.7z M9.9 19.4v-1a3.2 3.2 0 0 1 3.2 -3.2h2.4a3.2 3.2 0 0 1 3.2 3.2v1z",
        ["card-art-choice"] = "M4.4 2h8.8a2.2 2.2 0 0 1 2.2 2.2v.6h-5.8a3.2 3.2 0 0 0 -3.2 3.2v9.6h-2a2.2 2.2 0 0 1 -2.2 -2.2v-11.2a2.2 2.2 0 0 1 2.2 -2.2z M10.4 6h9.2a2.4 2.4 0 0 1 2.4 2.4v11.2a2.4 2.4 0 0 1 -2.4 2.4h-9.2a2.4 2.4 0 0 1 -2.4 -2.4v-11.2a2.4 2.4 0 0 1 2.4 -2.4zM15 9.8l1.2 2.8l2.8 1.2l-2.8 1.2l-1.2 2.8l-1.2 -2.8l-2.8 -1.2l2.8 -1.2z",
        ["static-portraits"] = "M5.6 2h12.8a2.6 2.6 0 0 1 2.6 2.6v14.8a2.6 2.6 0 0 1 -2.6 2.6h-12.8a2.6 2.6 0 0 1 -2.6 -2.6v-14.8a2.6 2.6 0 0 1 2.6 -2.6zM6.3 4.4h11.4a0.9 0.9 0 0 1 0.9 0.9v13.4a0.9 0.9 0 0 1 -0.9 0.9h-11.4a0.9 0.9 0 0 1 -0.9 -0.9v-13.4a0.9 0.9 0 0 1 0.9 -0.9z M11 6.4h2a1.7 1.7 0 0 1 1.7 1.7v2a1.7 1.7 0 0 1 -1.7 1.7h-2a1.7 1.7 0 0 1 -1.7 -1.7v-2a1.7 1.7 0 0 1 1.7 -1.7z M7 18.4v-2a3.2 3.2 0 0 1 3.2 -3.2h3.6a3.2 3.2 0 0 1 3.2 3.2v2z",
        ["replay-player"] = "M7.68 4.88A9.2 9.2 0 1 1 2.8 13L5.6 13A6.4 6.4 0 1 0 9 7.35Z M4.3 2.49Q4.2 1.8 4.83 2.11L10.77 5.09Q11.4 5.4 10.86 5.85L5.94 9.95Q5.4 10.4 5.3 9.71Z M9.8 9.8Q9.8 9.2 10.31 9.51L15.49 12.69Q16 13 15.49 13.31L10.31 16.49Q9.8 16.8 9.8 16.2Z",
        ["plugin-manage"] = "M9.5 2h5v3h4.5v5h3v5h-3v5h-14v-5H2v-5h3V5h4.5zM8 8v9h8V8z",
        ["plugin"] = "M3 3h8v8H3zM13 13h8v8h-8zM13 3h8v8h-8zM3 13h8v8H3z",
    };

    internal static IEnumerable<string> All => Paths.Keys;

    internal static bool Has(string id) => id != null && Paths.ContainsKey(id);

    /// <summary>How much of every cell of a square of side by side is covered, 0 to 255, from the upper left.</summary>
    internal static byte[] Cover(string id, int side)
    {
        var cover = new byte[side * side];
        if (!Has(id)) return cover;
        string path = Paths[id];
        float width = 0f;
        if (char.IsDigit(path[0]))
        {
            int gap = path.IndexOf(' ');
            width = float.Parse(path.Substring(0, gap), CultureInfo.InvariantCulture);
            path = path.Substring(gap + 1);
        }
        List<List<float>> lines = Flatten(path);
        if (width > 0f) Stroke(lines, width * .5f, side, cover);
        else Fill(lines, side, cover);
        return cover;
    }

    // Four lines through every row of cells, each with its exact ends.
    private static void Fill(List<List<float>> lines, int side, byte[] cover)
    {
        const int Rows = 4;
        float toField = Field / side;
        var row = new float[side];
        var cuts = new List<float>();
        for (int y = 0; y < side; y++)
        {
            Array.Clear(row, 0, side);
            for (int r = 0; r < Rows; r++)
            {
                float at = (y + (r + .5f) / Rows) * toField;
                cuts.Clear();
                foreach (List<float> line in lines)
                {
                    int count = line.Count / 2;
                    for (int i = 0; i < count; i++)
                    {
                        int next = (i + 1) % count;
                        float ay = line[i * 2 + 1], by = line[next * 2 + 1];
                        if (ay <= at == by <= at) continue;
                        float ax = line[i * 2], bx = line[next * 2];
                        cuts.Add((ax + (at - ay) / (by - ay) * (bx - ax)) / toField);
                    }
                }
                cuts.Sort();
                for (int c = 0; c + 1 < cuts.Count; c += 2) Span(row, side, cuts[c], cuts[c + 1]);
            }
            for (int x = 0; x < side; x++) cover[y * side + x] = (byte)(Math.Min(1f, row[x] / Rows) * 255f + .5f);
        }
    }

    private static void Span(float[] row, int side, float from, float to)
    {
        from = Math.Max(0f, from);
        to = Math.Min(side, to);
        if (to <= from) return;
        int first = (int)from, last = Math.Min(side - 1, (int)to);
        if (first == last)
        {
            row[first] += to - from;
            return;
        }
        row[first] += first + 1 - from;
        for (int x = first + 1; x < last; x++) row[x] += 1f;
        row[last] += to - last;
    }

    private static void Stroke(List<List<float>> lines, float half, int side, byte[] cover)
    {
        float toField = Field / side;
        foreach (List<float> line in lines)
        {
            for (int i = 0; i + 3 < line.Count; i += 2)
            {
                float ax = line[i], ay = line[i + 1], bx = line[i + 2], by = line[i + 3];
                float dx = bx - ax, dy = by - ay, length = (float)Math.Sqrt(dx * dx + dy * dy);
                if (length < .001f) continue;
                dx /= length;
                dy /= length;
                int left = Math.Max(0, (int)((Math.Min(ax, bx) - half * 1.5f) / toField)), right = Math.Min(side - 1, (int)((Math.Max(ax, bx) + half * 1.5f) / toField));
                int top = Math.Max(0, (int)((Math.Min(ay, by) - half * 1.5f) / toField)), bottom = Math.Min(side - 1, (int)((Math.Max(ay, by) + half * 1.5f) / toField));
                for (int y = top; y <= bottom; y++)
                for (int x = left; x <= right; x++)
                {
                    float px = (x + .5f) * toField - ax, py = (y + .5f) * toField - ay;
                    float along = px * dx + py * dy, across = Math.Abs(px * dy - py * dx);
                    // Square ends, as wide as the line.
                    float out1 = Math.Max(-half - along, along - length - half), depth = -Math.Max(out1, across - half) / toField;
                    int value = (int)(Math.Min(1f, Math.Max(0f, depth + .5f)) * 255f + .5f);
                    if (value > cover[y * side + x]) cover[y * side + x] = (byte)value;
                }
            }
        }
    }

    // The path as closed lines of points, x and y in turn.
    internal static List<List<float>> Flatten(string path)
    {
        var lines = new List<List<float>>();
        List<float> line = null;
        int at = 0;
        char command = 'M';
        float x = 0f, y = 0f, startX = 0f, startY = 0f, bendX = 0f, bendY = 0f;
        while (true)
        {
            while (at < path.Length && (path[at] == ' ' || path[at] == ',')) at++;
            if (at >= path.Length) break;
            if (char.IsLetter(path[at])) command = path[at++];
            bool near = char.IsLower(command);
            float fromX = near ? x : 0f, fromY = near ? y : 0f;
            char kind = char.ToUpperInvariant(command);
            if (kind != 'C' && kind != 'S' && kind != 'Q')
            {
                bendX = x;
                bendY = y;
            }
            switch (kind)
            {
                case 'M':
                    x = fromX + Number(path, ref at);
                    y = fromY + Number(path, ref at);
                    lines.Add(line = new List<float> { x, y });
                    startX = x;
                    startY = y;
                    // More pairs after a move are lines.
                    command = near ? 'l' : 'L';
                    break;
                case 'L':
                    x = fromX + Number(path, ref at);
                    y = fromY + Number(path, ref at);
                    line = To(lines, line, x, y, startX, startY);
                    break;
                case 'H':
                    x = fromX + Number(path, ref at);
                    line = To(lines, line, x, y, startX, startY);
                    break;
                case 'V':
                    y = fromY + Number(path, ref at);
                    line = To(lines, line, x, y, startX, startY);
                    break;
                case 'C':
                case 'S':
                {
                    float ax, ay;
                    if (kind == 'C')
                    {
                        ax = fromX + Number(path, ref at);
                        ay = fromY + Number(path, ref at);
                    }
                    else
                    {
                        ax = 2f * x - bendX;
                        ay = 2f * y - bendY;
                    }
                    float bx = fromX + Number(path, ref at), by = fromY + Number(path, ref at);
                    float toX = fromX + Number(path, ref at), toY = fromY + Number(path, ref at);
                    for (int i = 1; i <= 8; i++)
                    {
                        float t = i / 8f, u = 1f - t;
                        line = To(lines, line, u * u * u * x + 3f * u * u * t * ax + 3f * u * t * t * bx + t * t * t * toX,
                            u * u * u * y + 3f * u * u * t * ay + 3f * u * t * t * by + t * t * t * toY, startX, startY);
                    }
                    bendX = bx;
                    bendY = by;
                    x = toX;
                    y = toY;
                    break;
                }
                case 'Q':
                {
                    float ax = fromX + Number(path, ref at), ay = fromY + Number(path, ref at);
                    float toX = fromX + Number(path, ref at), toY = fromY + Number(path, ref at);
                    for (int i = 1; i <= 6; i++)
                    {
                        float t = i / 6f, u = 1f - t;
                        line = To(lines, line, u * u * x + 2f * u * t * ax + t * t * toX, u * u * y + 2f * u * t * ay + t * t * toY, startX, startY);
                    }
                    x = toX;
                    y = toY;
                    break;
                }
                case 'A':
                {
                    float rx = Number(path, ref at), ry = Number(path, ref at);
                    Number(path, ref at);
                    bool far = Flag(path, ref at), sweep = Flag(path, ref at);
                    float toX = fromX + Number(path, ref at), toY = fromY + Number(path, ref at);
                    line = Arc(lines, line, x, y, rx, ry, far, sweep, toX, toY, startX, startY);
                    x = toX;
                    y = toY;
                    break;
                }
                case 'Z':
                    x = startX;
                    y = startY;
                    line = null;
                    break;
                default:
                    throw new FormatException("Unknown step in a glyph: " + command);
            }
        }
        return lines;
    }

    private static List<float> To(List<List<float>> lines, List<float> line, float x, float y, float startX, float startY)
    {
        // After a closed line the next one goes on from where that began.
        if (line == null) lines.Add(line = new List<float> { startX, startY });
        line.Add(x);
        line.Add(y);
        return line;
    }

    private static List<float> Arc(List<List<float>> lines, List<float> line, float x, float y, float rx, float ry, bool far, bool sweep, float toX, float toY, float startX, float startY)
    {
        double hx = (x - toX) / 2.0, hy = (y - toY) / 2.0;
        double fit = hx * hx / (rx * rx) + hy * hy / (ry * ry);
        if (fit > 1.0)
        {
            rx *= (float)Math.Sqrt(fit);
            ry *= (float)Math.Sqrt(fit);
        }
        double below = rx * rx * hy * hy + ry * ry * hx * hx;
        double k = below <= 0.0 ? 0.0 : Math.Sqrt(Math.Max(0.0, ((double)rx * rx * ry * ry - below) / below)) * (far == sweep ? -1.0 : 1.0);
        double cx = k * rx * hy / ry + (x + toX) / 2.0, cy = -k * ry * hx / rx + (y + toY) / 2.0;
        double from = Math.Atan2((y - cy) / ry, (x - cx) / rx), turn = Math.Atan2((toY - cy) / ry, (toX - cx) / rx) - from;
        if (sweep && turn < 0.0) turn += 2.0 * Math.PI;
        if (!sweep && turn > 0.0) turn -= 2.0 * Math.PI;
        int steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(turn) / (Math.PI / 8.0)));
        for (int i = 1; i <= steps; i++)
        {
            double angle = from + turn * i / steps;
            line = i == steps ? To(lines, line, toX, toY, startX, startY)
                : To(lines, line, (float)(cx + Math.Cos(angle) * rx), (float)(cy + Math.Sin(angle) * ry), startX, startY);
        }
        return line;
    }

    // The two flags of an arc may stand without a gap.
    private static bool Flag(string path, ref int at)
    {
        while (path[at] == ' ' || path[at] == ',') at++;
        return path[at++] == '1';
    }

    private static float Number(string path, ref int at)
    {
        while (path[at] == ' ' || path[at] == ',') at++;
        int from = at;
        bool dot = false;
        if (path[at] == '-') at++;
        while (at < path.Length && (char.IsDigit(path[at]) || path[at] == '.' && !dot))
        {
            dot |= path[at] == '.';
            at++;
        }
        return float.Parse(path.Substring(from, at - from), CultureInfo.InvariantCulture);
    }
}
