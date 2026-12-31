#nullable disable
using System.Globalization;
using UnityEngine;

namespace ValheimEncounters
{
    internal struct CaveMark
    {
        internal enum Call { Clear, Stay, Rescue }

        internal Vector3 Stone;
        internal float Height;
        internal Vector3 Landing;
        internal float Yaw;

        internal const float BoxRadius = 30f, BoxHalfHeight = 60f;
        private const float ColumnRadius = 45f, ColumnFoot = 300f;

        internal string Encode()
        {
            float[] v = { Stone.x, Stone.y, Stone.z, Height, Landing.x, Landing.y, Landing.z, Yaw };
            return string.Join(";", System.Array.ConvertAll(v, f => f.ToString("R", CultureInfo.InvariantCulture)));
        }

        internal static bool TryParse(string text, out CaveMark mark)
        {
            mark = default;
            string[] parts = (text ?? string.Empty).Split(';');
            if (parts.Length != 8) { return false; }
            float[] v = new float[8];
            for (int i = 0; i < 8; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) { return false; }
            }
            mark = new CaveMark { Stone = new Vector3(v[0], v[1], v[2]), Height = v[3], Landing = new Vector3(v[4], v[5], v[6]), Yaw = v[7] };
            return true;
        }

        internal bool InBox(Vector3 p) => Mathf.Abs(p.y - Stone.y - Height) < BoxHalfHeight && Side(p) < BoxRadius;

        private bool InColumn(Vector3 p) => p.y > Stone.y + ColumnFoot && p.y < Stone.y + Height + BoxHalfHeight && Side(p) < ColumnRadius;

        private float Side(Vector3 p)
        {
            float x = p.x - Stone.x, z = p.z - Stone.z;
            return Mathf.Sqrt(x * x + z * z);
        }

        internal Call Decide(Vector3 p, bool standing, bool login)
        {
            if (!InColumn(p)) { return Call.Clear; }
            if (InBox(p)) { return standing ? Call.Stay : Call.Rescue; }
            return login ? Call.Rescue : Call.Stay;
        }
    }
}
