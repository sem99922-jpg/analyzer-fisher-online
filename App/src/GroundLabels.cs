using System.Collections.Generic;

namespace FisherLogger
{
    /// <summary>
    /// Точные русские подписи типов дна и рельефа из локализации Fisher Online.
    /// Это справочник ID, а не карта распределения грунта: без игрового ID в точке
    /// Analyzer обязан показывать «нет данных», а не угадывать тип дна.
    /// </summary>
    public static class GroundLabels
    {
        private static readonly IReadOnlyDictionary<int, string> Types = new Dictionary<int, string>
        {
            [1] = "Ил",
            [2] = "Заиленный песок",
            [3] = "Песок",
            [4] = "Глина",
            [5] = "Галька",
            [6] = "Гладкий камень",
            [7] = "Ракушечник",
            [8] = "Трава",
            [9] = "Коряжник",
            [11] = "Риф",
            [12] = "Затонувший объект"
        };

        private static readonly IReadOnlyDictionary<int, string> Reliefs = new Dictionary<int, string>
        {
            [0] = "нет",
            [1] = "стол",
            [2] = "склон",
            [3] = "бровка",
            [4] = "яма",
            [5] = "отмель",
            [6] = "банка",
            [7] = "пологий склон"
        };

        public static string TypeName(int? id) =>
            id.HasValue && Types.TryGetValue(id.Value, out string? name) ? name :
            id.HasValue ? "неизвестный тип дна (ID " + id.Value + ")" : "нет данных";

        public static string ReliefName(int? id) =>
            id.HasValue && Reliefs.TryGetValue(id.Value, out string? name) ? name :
            id.HasValue ? "неизвестный рельеф (ID " + id.Value + ")" : "нет данных";
    }
}
