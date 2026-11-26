using System;
using System.Collections.Generic;
using System.Drawing;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>Wie eine Zelle der Feinplanung aussieht – für die Tabelle und den Ausdruck gleich.</summary>
    internal static class CellLook
    {
        /// <summary>Leichte Hinterlegung der Spalten der gewählten Abteilung.</summary>
        public static readonly Color DepartmentTint = Color.FromArgb(0xFF, 0xF6, 0xDB);

        public static readonly Color DepartmentHeader = Color.FromArgb(0xB7, 0x7A, 0x00);

        public static void For(PlanRow r, PlanColumn c, ICollection<string> departmentKeys, out Color back, out Color fore, out bool bold)
        {
            back = Color.Empty;
            fore = Color.Empty;
            bold = false;
            if (departmentKeys != null && departmentKeys.Contains(c.Key)) back = DepartmentTint;
            if (r.IsWeekend) back = Theme.Weekend;
            Color rc = Theme.RowColor(r.Hinterlegung);
            if (!rc.IsEmpty) back = rc;

            if (c.Kind != ColumnKind.Computed && c.Kind != ColumnKind.Number)
            {
                // Wie in Excel gilt die Statusfarbe für jede Zelle, die genau „x“, „in Bearbeitung“, „FG“ oder „verschachtelt“ enthält
                StatusKind st = Status.Classify(c.Get(r));
                if (st != StatusKind.None) Theme.StatusColors(st, out back, out fore);
            }
            if (r.IsRed(c.Key)) fore = Theme.RedText;
            if (c.Key == PlanColumns.KeyDatum && r.Datum.HasValue)
            {
                int w = r.MaterialWarning;
                if (w == 2) { fore = Theme.MaterialLate; bold = true; }
                else if (w == 1) { fore = Theme.MaterialTight; bold = true; }
                if (r.Datum.Value == DateTime.Today) bold = true;
            }
        }

        public static string MaterialTip(PlanRow r)
        {
            DateTime? m = Dates.ParseOrNull(r.MaterialEndmontage);
            if (!r.Datum.HasValue || !m.HasValue) return "";
            int days = (r.Datum.Value - m.Value).Days;
            switch (r.MaterialWarning)
            {
                case 2:
                    return "Material Endmontage kommt erst am " + Dates.Format(m) + (days == 0 ? " – am Endmontagetag selbst!" : " – " + (-days) + " Tage nach der Endmontage!");
                case 1:
                    return "Material Endmontage kommt am " + Dates.Format(m) + " – nur " + days + " Tage vor der Endmontage.";
                default:
                    return "";
            }
        }
    }
}
