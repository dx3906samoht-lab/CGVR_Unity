using System.Collections.Generic;
using UnityEngine;

namespace Beijing.HanoiMvp
{
    /// <summary>
    /// Self-authored procedural geometry: irregular toothed rings (the Hanoi pieces),
    /// fluted column shafts, seal fragments and simple lathe shapes.
    /// No third-party meshes are involved.
    /// </summary>
    public static class ProceduralMeshes
    {
        private sealed class Builder
        {
            public readonly List<Vector3> verts = new List<Vector3>();
            public readonly List<Vector3> norms = new List<Vector3>();
            public readonly List<int>[] tris;

            public Builder(int subMeshes)
            {
                tris = new List<int>[subMeshes];
                for (int i = 0; i < subMeshes; i++) tris[i] = new List<int>();
            }

            private void TriN(int sub, Vector3 a, Vector3 na, Vector3 b, Vector3 nb, Vector3 c, Vector3 nc, Vector3 hint)
            {
                Vector3 g = Vector3.Cross(b - a, c - a);
                if (g.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(g, hint) < 0f)
                {
                    Vector3 t = b; b = c; c = t;
                    Vector3 tn = nb; nb = nc; nc = tn;
                }
                int i0 = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                norms.Add(na); norms.Add(nb); norms.Add(nc);
                tris[sub].Add(i0); tris[sub].Add(i0 + 1); tris[sub].Add(i0 + 2);
            }

            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 hint)
            {
                TriN(sub, a, hint, b, hint, c, hint, hint);
            }

            public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 hint)
            {
                QuadN(sub, a, hint, b, hint, c, hint, d, hint, hint);
            }

            public void QuadN(int sub, Vector3 a, Vector3 na, Vector3 b, Vector3 nb, Vector3 c, Vector3 nc, Vector3 d, Vector3 nd, Vector3 hint)
            {
                TriN(sub, a, na, b, nb, c, nc, hint);
                TriN(sub, a, na, c, nc, d, nd, hint);
            }

            public Mesh ToMesh(string name, int subMeshes)
            {
                Mesh m = new Mesh();
                m.name = name;
                if (verts.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(verts);
                m.SetNormals(norms);
                m.subMeshCount = subMeshes;
                for (int i = 0; i < subMeshes; i++) m.SetTriangles(tris[i], i);
                m.RecalculateBounds();
                return m;
            }
        }

        private static Vector3 P(float x, float y, float z) => new Vector3(x, y, z);

        // ------------------------------------------------------------------ irregular toothed ring
        /// <summary>
        /// A hollow toothed ring (axis = Y): wide open bore, thick annular band, irregular outer teeth
        /// with staggered widths, lengths, skew and chipped top heights, raised inner lip + rim step + hex bolts.
        /// Submesh 0 = ring body, submesh 1 = dark accent (inner lip, bolts).
        /// </summary>
        public static Mesh CreateToothedRing(float bodyR, float tipR, float boreR, float thickness, int teeth, int seed)
        {
            Builder B = new Builder(2);
            System.Random rng = new System.Random(seed * 7919 + 101);
            float halfT = thickness * 0.5f;
            float pitch = Mathf.PI * 2f / teeth;
            float extNominal = tipR - bodyR;

            // ---- irregular outer tooth loop: angle, radius, top-height jitter
            // The OUTER RADIUS ENVELOPE is strictly fixed at tipR (with every third tooth reaching
            // tipR exactly), so a spinning ring never appears to grow or shrink. Irregularity is
            // expressed only through tooth width, skew, gap width and top-height chipping.
            List<float> ang = new List<float>();
            List<float> rad = new List<float>();
            List<float> jit = new List<float>();
            for (int i = 0; i < teeth; i++)
            {
                float b = i * pitch;
                float rr = Mathf.Lerp(0.21f, 0.34f, (float)rng.NextDouble());   // root half width (fraction of pitch)
                float tt = Mathf.Lerp(0.065f, 0.165f, (float)rng.NextDouble()); // tip half width
                if (tt > rr * 0.72f) tt = rr * 0.72f;
                float ext = (i % 3 == 0) ? 1.0f : Mathf.Lerp(0.94f, 1.0f, (float)rng.NextDouble()); // constant envelope
                float sk = ((float)rng.NextDouble() - 0.5f) * 0.07f;            // skew (pitch units)
                float aR = rr * pitch, aT = tt * pitch, skA = sk * pitch;
                float rT = bodyR + extNominal * ext;
                float j = Mathf.Lerp(0f, 0.008f, (float)rng.NextDouble());

                // root before tooth
                ang.Add(b + skA - aR); rad.Add(bodyR); jit.Add(0f);
                // left flank + flat tip at the fixed outer radius
                ang.Add(b + skA - aT); rad.Add(rT); jit.Add(j);
                ang.Add(b + skA - aT * 0.25f); rad.Add(rT); jit.Add(j * 0.8f);
                ang.Add(b + skA + aT * 0.45f); rad.Add(rT); jit.Add(j);
                ang.Add(b + skA + aT); rad.Add(rT); jit.Add(j * 0.6f);
                // root after tooth
                ang.Add(b + skA + aR); rad.Add(bodyR); jit.Add(0f);
                // gap midpoint
                ang.Add(b + 0.5f * pitch); rad.Add(bodyR); jit.Add(0f);
            }
            int n = ang.Count;

            // top / bottom faces between the irregular outer loop and the circular bore
            for (int i = 0; i < n; i++)
            {
                int k = (i + 1) % n;
                float a0 = ang[i], a1 = ang[k];
                Vector3 o0t = P(Mathf.Cos(a0) * rad[i], halfT + jit[i], Mathf.Sin(a0) * rad[i]);
                Vector3 o1t = P(Mathf.Cos(a1) * rad[k], halfT + jit[k], Mathf.Sin(a1) * rad[k]);
                Vector3 i0t = P(Mathf.Cos(a0) * boreR, halfT, Mathf.Sin(a0) * boreR);
                Vector3 i1t = P(Mathf.Cos(a1) * boreR, halfT, Mathf.Sin(a1) * boreR);
                B.Quad(0, o0t, o1t, i1t, i0t, Vector3.up);

                Vector3 o0b = P(Mathf.Cos(a0) * rad[i], -halfT, Mathf.Sin(a0) * rad[i]);
                Vector3 o1b = P(Mathf.Cos(a1) * rad[k], -halfT, Mathf.Sin(a1) * rad[k]);
                Vector3 i0b = P(Mathf.Cos(a0) * boreR, -halfT, Mathf.Sin(a0) * boreR);
                Vector3 i1b = P(Mathf.Cos(a1) * boreR, -halfT, Mathf.Sin(a1) * boreR);
                B.Quad(0, o0b, o1b, i1b, i0b, Vector3.down);

                // outer wall (crisp machined flanks, segmented per tooth / gap)
                Vector2 m = new Vector2(Mathf.Cos(a0) + Mathf.Cos(a1), Mathf.Sin(a0) + Mathf.Sin(a1)) * 0.5f;
                Vector3 outN = new Vector3(m.x, 0f, m.y).normalized;
                B.Quad(0, o0b, o1b, o1t, o0t, outN);
            }

            // smooth inner bore wall
            int seg = 64;
            for (int k = 0; k < seg; k++)
            {
                float a0 = k * Mathf.PI * 2f / seg, a1 = (k + 1) * Mathf.PI * 2f / seg;
                Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                Vector3 n0 = new Vector3(-d0.x, 0f, -d0.y), n1 = new Vector3(-d1.x, 0f, -d1.y);
                B.QuadN(0,
                    P(d0.x * boreR, -halfT, d0.y * boreR), n0,
                    P(d1.x * boreR, -halfT, d1.y * boreR), n1,
                    P(d1.x * boreR, halfT, d1.y * boreR), n1,
                    P(d0.x * boreR, halfT, d0.y * boreR), n0, n0 + n1);
            }

            // raised machined rim step near the tooth root on both faces
            float rimIn = bodyR - 0.045f, rimOut = bodyR - 0.012f, rimH = 0.006f;
            for (int side = -1; side <= 1; side += 2)
            {
                float yFace = side * halfT;
                float yTop = side * (halfT + rimH);
                Vector3 nUp = side > 0 ? Vector3.up : Vector3.down;
                for (int k = 0; k < seg; k++)
                {
                    float a0 = k * Mathf.PI * 2f / seg, a1 = (k + 1) * Mathf.PI * 2f / seg;
                    Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                    Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                    Vector3 n0 = new Vector3(d0.x, 0f, d0.y), n1 = new Vector3(d1.x, 0f, d1.y);
                    B.QuadN(0,
                        P(d0.x * rimIn, yTop, d0.y * rimIn), nUp, P(d1.x * rimIn, yTop, d1.y * rimIn), nUp,
                        P(d1.x * rimOut, yTop, d1.y * rimOut), nUp, P(d0.x * rimOut, yTop, d0.y * rimOut), nUp, nUp);
                    B.QuadN(0, P(d0.x * rimOut, yFace, d0.y * rimOut), n0, P(d1.x * rimOut, yFace, d1.y * rimOut), n1,
                        P(d1.x * rimOut, yTop, d1.y * rimOut), n1, P(d0.x * rimOut, yTop, d0.y * rimOut), n0, n0 + n1);
                    B.QuadN(0, P(d0.x * rimIn, yFace, d0.y * rimIn), -n0, P(d1.x * rimIn, yFace, d1.y * rimIn), -n1,
                        P(d1.x * rimIn, yTop, d1.y * rimIn), -n1, P(d0.x * rimIn, yTop, d0.y * rimIn), -n0, -n0 - n1);
                }
            }

            // dark accent inner lip around the bore (both faces)
            float lipOut = boreR + 0.042f, lipH = 0.007f;
            for (int side = -1; side <= 1; side += 2)
            {
                float yFace = side * halfT;
                float yTop = side * (halfT + lipH);
                Vector3 nUp = side > 0 ? Vector3.up : Vector3.down;
                for (int k = 0; k < seg; k++)
                {
                    float a0 = k * Mathf.PI * 2f / seg, a1 = (k + 1) * Mathf.PI * 2f / seg;
                    Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                    Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                    Vector3 n0 = new Vector3(d0.x, 0f, d0.y), n1 = new Vector3(d1.x, 0f, d1.y);
                    B.QuadN(1, P(d0.x * boreR, yTop, d0.y * boreR), nUp, P(d1.x * boreR, yTop, d1.y * boreR), nUp,
                        P(d1.x * lipOut, yTop, d1.y * lipOut), nUp, P(d0.x * lipOut, yTop, d0.y * lipOut), nUp, nUp);
                    B.QuadN(1, P(d0.x * lipOut, yFace, d0.y * lipOut), n0, P(d1.x * lipOut, yFace, d1.y * lipOut), n1,
                        P(d1.x * lipOut, yTop, d1.y * lipOut), n1, P(d0.x * lipOut, yTop, d0.y * lipOut), n0, n0 + n1);
                }
            }

            // irregular hex bolts on both faces
            int bolts = 7 + seed % 4;
            float boltCircle = (boreR + bodyR) * 0.5f;
            for (int j = 0; j < bolts; j++)
            {
                float angB = (j + 0.15f * ((float)rng.NextDouble() - 0.5f)) * Mathf.PI * 2f / bolts + seed * 0.37f;
                float circle = boltCircle + ((float)rng.NextDouble() - 0.5f) * 0.035f;
                float boltR = Mathf.Lerp(0.030f, 0.044f, (float)rng.NextDouble());
                float boltH = Mathf.Lerp(0.010f, 0.017f, (float)rng.NextDouble());
                Vector2 c = new Vector2(Mathf.Cos(angB), Mathf.Sin(angB)) * circle;
                for (int side = -1; side <= 1; side += 2)
                {
                    float y0 = side * halfT;
                    float y1 = side * (halfT + boltH);
                    Vector3 nCap = side > 0 ? Vector3.up : Vector3.down;
                    Vector2[] ring2 = new Vector2[6];
                    for (int k = 0; k < 6; k++)
                    {
                        float ha = angB + k * Mathf.PI / 3f;
                        ring2[k] = c + new Vector2(Mathf.Cos(ha), Mathf.Sin(ha)) * boltR;
                    }
                    for (int k = 0; k < 6; k++)
                    {
                        int k2 = (k + 1) % 6;
                        Vector2 mid = (ring2[k] + ring2[k2]) * 0.5f - c;
                        Vector3 nSide = new Vector3(mid.x, 0f, mid.y).normalized;
                        B.QuadN(1,
                            P(ring2[k].x, y0, ring2[k].y), nSide, P(ring2[k2].x, y0, ring2[k2].y), nSide,
                            P(ring2[k2].x, y1, ring2[k2].y), nSide, P(ring2[k].x, y1, ring2[k].y), nSide, nSide);
                    }
                    for (int k = 1; k < 5; k++)
                    {
                        B.Tri(1, P(ring2[0].x, y1, ring2[0].y), P(ring2[k].x, y1, ring2[k].y), P(ring2[k + 1].x, y1, ring2[k + 1].y), nCap);
                    }
                }
            }

            return B.ToMesh("ToothedRing", 2);
        }

        // ------------------------------------------------------------------ fluted column shaft
        /// <summary>Tall fluted shaft (axis Y, centred at y=0) with gentle taper and smooth normals.</summary>
        public static Mesh CreateFlutedColumn(float height, float rBottom, float rTop, int flutes, float fluteDepth, int heightSegs = 12)
        {
            int around = flutes * 4;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int j = 0; j <= heightSegs; j++)
            {
                float t = j / (float)heightSegs;
                float y = -height * 0.5f + height * t;
                float baseR = Mathf.Lerp(rBottom, rTop, Mathf.Pow(t, 0.85f));
                for (int i = 0; i < around; i++)
                {
                    float a = i * Mathf.PI * 2f / around;
                    float flute = 1f - fluteDepth * 0.5f * (1f - Mathf.Cos(flutes * a));
                    float r = baseR * flute;
                    verts.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                }
            }
            for (int j = 0; j < heightSegs; j++)
            {
                for (int i = 0; i < around; i++)
                {
                    int i1 = (i + 1) % around;
                    int a = j * around + i, b = j * around + i1;
                    int c = (j + 1) * around + i, d = (j + 1) * around + i1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }
            Mesh m = new Mesh();
            m.name = "FlutedColumn";
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Lathe solid for mouldings / capitals (axis Y, centred at y=0), capped top &amp; bottom.</summary>
        public static Mesh CreateLathe(float rBottom, float rTop, float height, int sides = 28)
        {
            Builder B = new Builder(1);
            float halfH = height * 0.5f;
            for (int k = 0; k < sides; k++)
            {
                float a0 = k * Mathf.PI * 2f / sides, a1 = (k + 1) * Mathf.PI * 2f / sides;
                Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                Vector3 n0 = new Vector3(d0.x, 0f, d0.y), n1 = new Vector3(d1.x, 0f, d1.y);
                B.QuadN(0,
                    P(d0.x * rBottom, -halfH, d0.y * rBottom), n0, P(d1.x * rBottom, -halfH, d1.y * rBottom), n1,
                    P(d1.x * rTop, halfH, d1.y * rTop), n1, P(d0.x * rTop, halfH, d0.y * rTop), n0, n0 + n1);
                if (rTop > 0.0001f)
                {
                    B.Tri(0, P(0f, halfH, 0f), P(d0.x * rTop, halfH, d0.y * rTop), P(d1.x * rTop, halfH, d1.y * rTop), Vector3.up);
                }
                if (rBottom > 0.0001f)
                {
                    B.Tri(0, P(0f, -halfH, 0f), P(d0.x * rBottom, -halfH, d0.y * rBottom), P(d1.x * rBottom, -halfH, d1.y * rBottom), Vector3.down);
                }
            }
            return B.ToMesh("Lathe", 1);
        }

        // ------------------------------------------------------------------ seal fragments / fx
        /// <summary>
        /// An annular-sector plate in the XY plane (faces the -Z camera), thickness along Z,
        /// re-centred on the given pivot. Used for the interlocked seal fragments.
        /// </summary>
        public static Mesh CreateRingSector(float rIn, float rOut, float startDeg, float endDeg, float thickness, int segments, Vector2 pivot)
        {
            Builder B = new Builder(1);
            float z0 = -thickness * 0.5f, z1 = thickness * 0.5f;
            float a0 = startDeg * Mathf.Deg2Rad, a1 = endDeg * Mathf.Deg2Rad;
            Vector3 Q(float x, float y, float z) => new Vector3(x - pivot.x, y - pivot.y, z);
            for (int k = 0; k < segments; k++)
            {
                float t0 = Mathf.Lerp(a0, a1, k / (float)segments);
                float t1 = Mathf.Lerp(a0, a1, (k + 1) / (float)segments);
                Vector2 d0 = new Vector2(Mathf.Cos(t0), Mathf.Sin(t0));
                Vector2 d1 = new Vector2(Mathf.Cos(t1), Mathf.Sin(t1));
                Vector3 n0 = new Vector3(d0.x, d0.y, 0f), n1 = new Vector3(d1.x, d1.y, 0f);
                B.Quad(0, Q(d0.x * rIn, d0.y * rIn, z0), Q(d1.x * rIn, d1.y * rIn, z0), Q(d1.x * rOut, d1.y * rOut, z0), Q(d0.x * rOut, d0.y * rOut, z0), Vector3.back);
                B.Quad(0, Q(d0.x * rIn, d0.y * rIn, z1), Q(d1.x * rIn, d1.y * rIn, z1), Q(d1.x * rOut, d1.y * rOut, z1), Q(d0.x * rOut, d0.y * rOut, z1), Vector3.forward);
                B.QuadN(0, Q(d0.x * rOut, d0.y * rOut, z0), n0, Q(d1.x * rOut, d1.y * rOut, z0), n1, Q(d1.x * rOut, d1.y * rOut, z1), n1, Q(d0.x * rOut, d0.y * rOut, z1), n0, n0 + n1);
                B.QuadN(0, Q(d0.x * rIn, d0.y * rIn, z0), -n0, Q(d1.x * rIn, d1.y * rIn, z0), -n1, Q(d1.x * rIn, d1.y * rIn, z1), -n1, Q(d0.x * rIn, d0.y * rIn, z1), -n0, -n0 - n1);
            }
            Vector2 dS = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)), dE = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
            Vector3 nS = new Vector3(dS.y, -dS.x, 0f), nE = new Vector3(-dE.y, dE.x, 0f);
            B.Quad(0, Q(dS.x * rIn, dS.y * rIn, z0), Q(dS.x * rOut, dS.y * rOut, z0), Q(dS.x * rOut, dS.y * rOut, z1), Q(dS.x * rIn, dS.y * rIn, z1), nS);
            B.Quad(0, Q(dE.x * rIn, dE.y * rIn, z0), Q(dE.x * rOut, dE.y * rOut, z0), Q(dE.x * rOut, dE.y * rOut, z1), Q(dE.x * rIn, dE.y * rIn, z1), nE);
            return B.ToMesh("SealSector", 1);
        }

        /// <summary>
        /// A single stadium-shaped chain link (elongated oval ring) lying in the XY plane, long axis = X,
        /// tube thickness = wire. Used for the chains binding the ram bust.
        /// </summary>
        public static Mesh CreateChainLink(float length, float width, float wire, int arcSegs = 8, int sides = 6)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            float halfA = Mathf.Max(0.002f, length * 0.5f - width * 0.5f);
            float b = Mathf.Max(0.002f, width * 0.5f - wire);
            var raw = new List<Vector2>();
            raw.Add(new Vector2(-halfA, b));
            raw.Add(new Vector2(halfA, b));
            for (int i = 1; i <= arcSegs; i++)
            {
                float ang = Mathf.PI * 0.5f - Mathf.PI * i / arcSegs;
                raw.Add(new Vector2(halfA + Mathf.Cos(ang) * b, Mathf.Sin(ang) * b));
            }
            raw.Add(new Vector2(-halfA, -b));
            for (int i = 1; i < arcSegs; i++)
            {
                float ang = -Mathf.PI * 0.5f - Mathf.PI * i / arcSegs;
                raw.Add(new Vector2(-halfA + Mathf.Cos(ang) * b, Mathf.Sin(ang) * b));
            }
            int n = raw.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 p = raw[i];
                Vector2 t = raw[(i + 1) % n] - raw[(i - 1 + n) % n];
                if (t.sqrMagnitude < 1e-10f) t = Vector2.right;
                t.Normalize();
                Vector2 n2 = new Vector2(-t.y, t.x);
                for (int s = 0; s < sides; s++)
                {
                    float phi = Mathf.PI * 2f * s / sides;
                    Vector3 off = new Vector3(n2.x, n2.y, 0f) * (Mathf.Cos(phi) * wire) + new Vector3(0f, 0f, Mathf.Sin(phi) * wire);
                    verts.Add(new Vector3(p.x, p.y, 0f) + off);
                    norms.Add(off.normalized);
                }
            }
            for (int i = 0; i < n; i++)
            {
                int i2 = (i + 1) % n;
                for (int s = 0; s < sides; s++)
                {
                    int s2 = (s + 1) % sides;
                    int v00 = i * sides + s, v01 = i * sides + s2;
                    int v10 = i2 * sides + s, v11 = i2 * sides + s2;
                    tris.Add(v00); tris.Add(v01); tris.Add(v10);
                    tris.Add(v01); tris.Add(v11); tris.Add(v10);
                }
            }
            Mesh m = new Mesh();
            m.name = "ChainLink";
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Flat ring in the XY plane facing -Z (used for the shockwave and the landing ghost).</summary>
        public static Mesh CreateFlatRing(float rIn, float rOut, int segments)
        {
            Builder B = new Builder(1);
            for (int k = 0; k < segments; k++)
            {
                float a0 = k * Mathf.PI * 2f / segments, a1 = (k + 1) * Mathf.PI * 2f / segments;
                Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                B.Quad(0, P(d0.x * rIn, d0.y * rIn, 0f), P(d1.x * rIn, d1.y * rIn, 0f), P(d1.x * rOut, d1.y * rOut, 0f), P(d0.x * rOut, d0.y * rOut, 0f), Vector3.back);
            }
            return B.ToMesh("FlatRing", 1);
        }

        /// <summary>
        /// Open-ended hollow cylinder shell centred on the origin, axis along Y, normals facing outward.
        /// No top/bottom caps — used as a translucent glow sleeve around the selected column.
        /// </summary>
        public static Mesh CreateColumnShell(float rBottom, float rTop, float height, int segments)
        {
            Builder B = new Builder(1);
            float y0 = -height * 0.5f, y1 = height * 0.5f;
            for (int k = 0; k < segments; k++)
            {
                float a0 = k * Mathf.PI * 2f / segments, a1 = (k + 1) * Mathf.PI * 2f / segments;
                Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                Vector3 n0 = new Vector3(d0.x, 0f, d0.y);
                Vector3 n1 = new Vector3(d1.x, 0f, d1.y);
                // outward-facing side wall
                B.QuadN(0,
                    P(d0.x * rBottom, y0, d0.y * rBottom), n0,
                    P(d1.x * rBottom, y0, d1.y * rBottom), n1,
                    P(d1.x * rTop, y1, d1.y * rTop), n1,
                    P(d0.x * rTop, y1, d0.y * rTop), n0,
                    n0 + n1);
            }
            return B.ToMesh("ColumnShell", 1);
        }
    }
}
