#nullable enable
using System;
using System.Linq;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Rendering;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Ritar slutbossens två stora effekter: jättens energiboll och slut-övergången.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Utbruten medhjälpare till GameplayState (SRP)
    ///
    /// MOTIVERING:
    /// Effekterna är mycket ritkod som bara behövs i två korta stunder av slutstriden.
    /// BossFight bestämmer när de pågår, den här klassen bara hur de ser ut.
    ///
    /// ANVÄNDNING:
    /// Skapas av GameplayState, som anropar metoderna i Draw(). Ordningen bestäms där, eftersom
    /// en del ska ligga bakom objekten och en del framför.
    /// Slumpen delas med GameplayState: ändras ordningen på dragningarna så ändras hela omgången.
    /// </remarks>
    internal sealed class BossFightRenderer
    {
        private readonly IRenderContext _rc;
        private readonly Random _rng;
        private readonly BossFight _boss;

        public BossFightRenderer(IRenderContext renderContext, Random rng, BossFight boss)
        {
            _rc = renderContext;
            _rng = rng;
            _boss = boss;
        }

        // ── Slut-övergång (akt 4 → slutskärm) ─────────────────────────────────────
        // Rendering av BossFinaleTransition: en vit iris-in som växer bakom hjälten plus bossens
        // pixel-explosion. Ren rendering (som all annan DrawSelf-kod) — timing/kurvor ligger i den
        // testbara BossFinaleTransition; här översätts bara 0..1-värdena till pixlar.

        private const int FinaleEdgeBand = 3;   // bredd (px) på cirkelns dithrade ytterkant

        /// <summary>Ritar den växande vita cirkeln, centrerad på hjältens kropp, med en brusig
        /// (dithrad) ytterkant så den "äter" banan lite organiskt.</summary>
        public void DrawFinaleCircle(CameraView cam, GameContext context)
        {
            float growth = _boss.Finale!.CircleGrowth01;
            if (growth <= 0f || context.Player == null) return;

            int cx = ScreenPixel(context.Player.px + 0.5f, cam.OffsetX);   // centrera på kroppen
            int cy = ScreenPixel(context.Player.py + 0.5f, cam.OffsetY);

            // Maxradie = avstånd till hörnet längst bort → cirkeln täcker garanterat hela skärmen.
            int maxR = MaxCornerDistance(cx, cy, context.ScreenWidth, context.ScreenHeight);
            FillCircle(cx, cy, (int)(growth * maxR), RenderColor.White, FinaleEdgeBand);
        }

        /// <summary>
        /// Ritar en fylld cirkel via horisontella scanlines (FillRect per rad). Om
        /// <paramref name="ditherBand"/> &gt; 0 ditheras de yttersta pixlarna (avtagande sannolikhet
        /// utåt) → en brusig, "ätande" kant. Delas av slut-övergången och jätte-materialiseringen.
        /// </summary>
        private void FillCircle(int cx, int cy, int r, RenderColor color, int ditherBand)
        {
            if (r <= 0) return;
            int w = _rc.ScreenWidth;
            int h = _rc.ScreenHeight;
            int rSq = r * r;
            for (int y = Math.Max(0, cy - r); y <= Math.Min(h - 1, cy + r); y++)
            {
                int dy = y - cy;
                int half = (int)Math.Sqrt(rSq - dy * dy);

                int solid = ditherBand > 0 ? Math.Max(0, half - ditherBand) : half;
                int left  = Math.Max(0, cx - solid);
                int right = Math.Min(w - 1, cx + solid);
                if (right >= left)
                    _rc.FillRect(left, y, right - left + 1, 1, color);

                for (int e = solid + 1; e <= half && ditherBand > 0; e++)
                {
                    float pEdge = 1f - (float)(e - solid) / (ditherBand + 1);
                    int rx = cx + e;
                    if (rx >= 0 && rx < w && _rng.NextDouble() < pEdge) _rc.DrawPixel(rx, y, color);
                    int lx = cx - e;
                    if (lx >= 0 && lx < w && _rng.NextDouble() < pEdge) _rc.DrawPixel(lx, y, color);
                }
            }
        }

        /// <summary>Ritar bossens pixel-explosion — skärvor (cyan/magenta/vitt) som slungas radiellt
        /// utåt från där bossen stod, med utbredningen driven av poff-förloppet.</summary>
        public void DrawFinalePoff(CameraView cam, GameContext context)
        {
            if (!_boss.Finale!.BossPoffed) return;
            float p = _boss.Finale.PoffProgress01;
            if (p >= 1f) return;   // skärvorna har flugit ut → inget mer att rita

            var scarlet = context.ActiveObjects.OfType<DynamicCreatureMirrorScarlet>().FirstOrDefault();
            if (scarlet == null) return;

            int bx = ScreenPixel(scarlet.px + 0.5f, cam.OffsetX);
            int by = ScreenPixel(scarlet.py + 0.5f, cam.OffsetY);

            const int shards  = 48;
            const int maxDist = 26;
            for (int i = 0; i < shards; i++)
            {
                double ang   = i * (Math.PI * 2 / shards) + (_rng.NextDouble() - 0.5) * 0.3;
                double reach = maxDist * p * (0.55 + _rng.NextDouble() * 0.45);
                int sxp = bx + (int)(Math.Cos(ang) * reach);
                int syp = by + (int)(Math.Sin(ang) * reach);
                var col = _rng.Next(3) switch
                {
                    0 => new RenderColor(40, 230, 230),   // cyan
                    1 => new RenderColor(230, 40, 230),   // magenta
                    _ => RenderColor.White,
                };
                _rc.FillRect(sxp, syp, 2 + _rng.Next(0, 2), 2 + _rng.Next(0, 2), col);
            }
        }

        /// <summary>World- → skärm-pixel längs en axel (samma avrundning som DynamicGameObject.ToPixel).</summary>
        private static int ScreenPixel(float world, float cameraOffset)
            => (int)Math.Round((world - cameraOffset) * GameConstants.TileSize, MidpointRounding.AwayFromZero);

        /// <summary>Avstånd (px) från (cx,cy) till skärmens mest avlägsna hörn — cirkelns fulla radie.</summary>
        private static int MaxCornerDistance(int cx, int cy, int w, int h)
        {
            int dxMax = Math.Max(cx, w - 1 - cx);
            int dyMax = Math.Max(cy, h - 1 - cy);
            return (int)Math.Ceiling(Math.Sqrt((double)dxMax * dxMax + dyMax * dyMax));
        }

        // ── Akt 3: jätte-materialisering ──────────────────────────────────────────
        // Rendering av GiantMaterialization: en energiboll i jättens isblå/cyan-palett som byggs upp
        // och kollapsar, plus en cyan/magenta glitch-gnist-burst. Timing/kurvor ligger i den testbara
        // GiantMaterialization; här översätts bara 0..1-värdena till pixlar.

        private const float GiantMatRadiusTiles = 6.5f;   // bollens fulla radie ≈ jättens storlek
        // Koncentriska band, ytterst → innerst (jättens kalla palett med het kärna).
        private static readonly RenderColor[] GiantMatBands =
        {
            new RenderColor( 20,  60, 120),   // mörk isblå ytterkant
            new RenderColor( 60, 130, 200),   // isblå
            new RenderColor(120, 220, 240),   // ljus cyan
            new RenderColor(230, 255, 255),   // nästan vit kärna
        };
        private static readonly float[] GiantMatBandFracs = { 1.0f, 0.72f, 0.45f, 0.22f };

        /// <summary>Skärm-mitt för jätte-materialiseringen = jättens kommande kropp-centrum.</summary>
        private void GiantMatCenter(CameraView cam, IMapData map, out int cx, out int cy)
        {
            float gx = (map.Width - BossFight.GiantWidthTiles) / 2f + BossFight.GiantNudgeX;   // samma som spawn i BossFight.ManageGiant
            cx = ScreenPixel(gx + BossFight.GiantWidthTiles / 2f, cam.OffsetX);
            cy = ScreenPixel(BossFight.GiantAnchorY + 4f, cam.OffsetY);              // ungefär torso-centrum
        }

        /// <summary>Ritar energibollen (bakom jätten): koncentriska palett-band med pulserande radie
        /// och dithrad ytterkant. Växer i Charge, kollapsar i Reveal och avslöjar jätten.</summary>
        public void DrawGiantMaterializeGlow(CameraView cam, GameContext context)
        {
            var mat = _boss.GiantMaterialize;
            if (mat == null || context.CurrentLevel == null) return;
            float rad01 = mat.BallRadius01;
            if (rad01 <= 0f) return;

            GiantMatCenter(cam, context.CurrentLevel, out int cx, out int cy);

            // Subtil energi-puls medan den laddar (dämpas när gnist-bursten tar över).
            float pulse = 1f + 0.08f * (float)Math.Sin(mat.Elapsed * 25f) * (1f - mat.SparkProgress01);
            int rOuter = (int)(rad01 * pulse * GiantMatRadiusTiles * GameConstants.TileSize);
            if (rOuter <= 0) return;

            for (int b = 0; b < GiantMatBands.Length; b++)
                FillCircle(cx, cy, (int)(rOuter * GiantMatBandFracs[b]), GiantMatBands[b],
                           b == 0 ? FinaleEdgeBand : 0);   // brusig kant bara på ytterbandet
        }

        /// <summary>Ritar cyan/magenta glitch-gnistorna som flyger radiellt utåt när jätten
        /// framträder (ovanpå allt). Utbredningen drivs av materialiseringens gnist-förlopp.</summary>
        public void DrawGiantMaterializeSparks(CameraView cam, GameContext context)
        {
            var mat = _boss.GiantMaterialize;
            if (mat == null || context.CurrentLevel == null) return;
            float sp = mat.SparkProgress01;
            if (sp <= 0f || sp >= 1f) return;

            GiantMatCenter(cam, context.CurrentLevel, out int cx, out int cy);

            const int shards = 44;
            int reachMax = (int)(GiantMatRadiusTiles * 1.2f * GameConstants.TileSize);
            for (int i = 0; i < shards; i++)
            {
                double ang   = i * (Math.PI * 2 / shards) + (_rng.NextDouble() - 0.5) * 0.3;
                double reach = reachMax * sp * (0.5 + _rng.NextDouble() * 0.5);
                int sxp = cx + (int)(Math.Cos(ang) * reach);
                int syp = cy + (int)(Math.Sin(ang) * reach);
                var col = _rng.Next(2) == 0 ? new RenderColor(40, 230, 230)    // cyan
                                            : new RenderColor(230, 40, 230);   // magenta
                _rc.FillRect(sxp, syp, 2 + _rng.Next(0, 2), 2 + _rng.Next(0, 2), col);
            }
        }
    }
}
