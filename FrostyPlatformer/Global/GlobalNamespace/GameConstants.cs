namespace FrostyPlatformer.Global
{
    /// <summary>
    /// Samlade spelkonstanter för Penguin After All.
    /// Ersätter magic numbers utspridda i kodbasen.
    /// </summary>
    public static class GameConstants
    {
        // ─────────────────────────────────────────────
        // Skärm och rendering
        // ─────────────────────────────────────────────
        public const int ScreenWidth       = 256;
        public const int ScreenHeight      = 224;
        public const int PixelWidth        = 4;
        public const int PixelHeight       = 4;
        public const int FrameRate         = -1;   // -1 = okappat

        // 16:9-presentation: spelet renderas i ett fast utsnitt (ViewWidth×ViewHeight
        // logiska spelpixlar = hur det ser ut maximerat på en 1080p-skärm) och skalas
        // för att FYLLA skärmen — samma bild på monitor och TV, bara olika stor.
        // ScreenWidth/Height (256×224) är kvar som designreferens (kameratester).
        public const int ViewWidth         = 480;
        public const int ViewHeight        = 270;
        // Standard fönsterstorlek (16:9) så fönsterläge också fyller utan svarta kanter.
        public const int WindowedWidth     = 1280;
        public const int WindowedHeight    = 720;

        public const int TileSize          = 16;   // Tile-storlek i pixlar
        public const int TileSheetColumns  = 5;    // Antal kolumner i tile-spritesheet
        public const int TileSheetRows     = 5;    // Antal rader i tile-spritesheet
        public const int FontCharWidth     = 8;    // Bitmappsteckensnittets bredd per tecken (pixlar)
        public const int FontCharHeight    = 8;    // Bitmappsteckensnittets höjd per tecken (pixlar)
        public const char FontFirstChar    = ' ';    // Första tecknet i bitmappsteckensnittet (32)
        public const char FontLastChar     = '\x7F'; // Sista tecknet (127). Tecken utanför syns inte alls


        // ─────────────────────────────────────────────
        // Fysik – gravitation och rörelse
        // ─────────────────────────────────────────────

        // Tre gravitationsstyrkor beroende på spelläge:
        public const float GravityPowerJump         = 17.0f;   // Hjälten i BPower-läge med hoppminne
        public const float GravityNormal            = 20.0f;   // Normal gravitation
        public const float GravityHeavy             = 21.0f;   // Tyngre gravitation (ej BPower)

        // Fall-hastighetsgränser:
        public const float FallSpeedThreshold       = 20.0f;   // Gräns för "faller snabbt"-tillstånd
        public const float FallSpeedMax             = 25.0f;   // Absolut fallhastighetstak (triggers detHarBallatUr)

        public const float JumpVelocity             = -9.3f;
        public const float JumpDamageRebound        = -8.5f;   // Studs uppåt vid hoppspark på fiende
        public const float EnemyJumpVelocity        = -7.7f;

        public const float MoveAccelerationGround   = 25.0f;
        public const float MoveAccelerationAir      = 15.0f;

        public const float MaxSpeedNormal           = 6.0f;
        public const float MaxSpeedPower            = 10.0f;

        public const float CollisionBorderPrecision = 0.000000005f;

        /// <summary>
        /// Inre Y-kant för kollisionsbox — håller bottenkontrollen innanför nuvarande tile
        /// och undviker att råka sampla golvtilen under objektet.
        /// Matchar det hårdkodade värdet i vänsterkollisionen.
        /// </summary>
        public const float HitboxInset = 0.9f;


        // ─────────────────────────────────────────────
        // Hopp – buffer, coyote time och studs-fönster (sekunder)
        // ─────────────────────────────────────────────
        // Tidsbaserade "grace"-fönster. Uttrycks som frames/60 så att den
        // ursprungliga 60 Hz-känslan bevaras, men eftersom de räknas ned med
        // elapsed-tid i stället för 1/frame blir spelkänslan frame-rate-oberoende
        // (samma realtid på 60, 120 och 144 Hz).
        public const float JumpBufferSeconds      = 5.0f  / 60.0f; // Så långt före landningen får hopptrycket komma
        public const float CeilingBonkSeconds     = 5.0f  / 60.0f; // Gravitation undertrycks efter takkontakt
        public const float EnemyStompWindowSeconds = 5.0f / 60.0f; // Studshopp tillåts efter stamp på fiende
        public const float CoyoteFallCutoffSeconds = 3.0f / 60.0f; // Efter så lång fritt fall stängs coyote-time
        public const float CoyoteFallCapSeconds   = 10.0f / 60.0f; // Tak för fall-räknaren (undviker obegränsad tillväxt)


        // ─────────────────────────────────────────────
        // Animationstider (sekunder)
        // ─────────────────────────────────────────────
        public const float AnimFrameSlow1  = 0.3f;
        public const float AnimFrameSlow2  = 0.6f;
        public const float AnimFrameSlow3  = 0.9f;

        public const float AnimFrameFast1  = 0.1f;
        public const float AnimFrameFast2  = 0.2f;
        public const float AnimFrameFast3  = 0.4f;

        public const float TextTypeSpeed   = 0.2f; // Tid per bokstav vid textanimation


        // ─────────────────────────────────────────────
        // Ljud
        // ─────────────────────────────────────────────
        /// <summary>Bas-volym för level editor-musiken — samma nivå som spelmusiken (1.0).</summary>
        public const float EditorMusicVolume = 1.0f;

        /// <summary>Volym för akt 4-temat (Acceptans) — medvetet lågmält, en bit under övriga BG-spårs 1.0.</summary>
        public const float AcceptanceMusicVolume = 0.4f;

        /// <summary>Tid (sek) från akt 4-start tills acceptance-temat börjar loopa. Fylls av
        /// intro-upptakten (acceptance_intro) som sväller ur tystnaden upp till temats nivå.</summary>
        public const float Act4MusicDelaySeconds = 5f;


        // ─────────────────────────────────────────────
        // Spellogik och regler
        // ─────────────────────────────────────────────
        public const int  SplashScreenDuration = 60;     // Frames splash-skärmen visas
        public const int  IdleTimeout          = 200;    // Frames innan idle-animering
        public const int  ObjectCleanupCount   = 4;      // RemoveCount-tröskel för objektborttagning
        public const int  PerfectEndingHealth  = 100;    // Hälsotröskel för perfekt slut

        // Energi-ekonomi: hjälten "föds" med StartingEnergi energier (= starthälsa), och det
        // finns TotalEnergiCount insamlingsbara ute i banorna. Tillsammans blir de MaxEnergi (100),
        // vilket också är MaxHealth. Slutvillkoret (EndState.DetermineEnding) och highscore-procenten
        // räknar StartingEnergi + insamlade, så att en full runda landar på exakt 100.
        // OBS: StartingEnergi speglar SaveSlot.HeroEnergi-defaulten (7) i FrostyPlatformer.Shared —
        // de ligger i olika assemblies och kan inte dela konstant, så håll dem i synk manuellt.
        public const int  StartingEnergi       = 7;      // Energier hjälten börjar med (= starthälsa)
        public const int  TotalEnergiCount     = 93;     // Insamlingsbara energier i banorna (CoinId 1–93)
        public const int  MaxEnergi            = StartingEnergi + TotalEnergiCount; // 100

        public const int  LastStageBeforeBoss  = 8;      // Sista vanliga banan; efter den kommer bossen

        // Antal egna banor spelaren kan skapa i level-editorn (slot1..slotN). Vald för att matcha
        // antalet banor i spelet. Enda källan — både editorns picker och Clear My Maps läser denna.
        public const int  MaxUserMapSlots      = 8;

        // Största banan som får läsas, i rutor per sida. Editorn gör högst 256x256, men en bana ritad i Tiled får vara större.
        public const int  MaxMapSide           = 1024;

        // Så många föremål får en bana ha, starten oräknad. Taket är högt så att alla sparade banor går att öppna.
        // Varje fiende jämförs med alla andra: 5000 fiender tar ungefär 300 ms per bild, segt men inte låst.
        public const int  MaxMapObjects        = 5000;



        // ─────────────────────────────────────────────
        // Hastighetsbegränsning (velocity clamp)
        // ─────────────────────────────────────────────
        public const float MaxVelocityX         = 10.0f;  // Max horisontell hastighet
        public const float MaxVelocityXCrash    = 11.0f;  // Crashgräns horisontellt (återställer till 0)
        public const float MaxVelocityYUp       = 10.0f;  // Max uppåthastighet
        public const float MaxVelocityYUpCrash  = 11.0f;  // Crashgräns uppåt (återställer till 0)


        // ─────────────────────────────────────────────
        // Luftmotstånd / bromsning (drag)
        // ─────────────────────────────────────────────
        public const float DragNormal           = 3.0f;   // Bromskoefficient normalt läge
        public const float DragBPower           = 2.0f;   // Bromskoefficient BPower-läge

        /// <summary>Tröskel under vilken vx sätts till exakt 0 (normal mark, normalt läge).</summary>
        public const float SlipperinessNormal         = 3.0f;
        /// <summary>Tröskel under vilken vx sätts till exakt 0 (normal mark, BPower).</summary>
        public const float SlipperinessNormalBPower   = 0.09f;
        /// <summary>Tröskel under vilken vx sätts till exakt 0 (isig mark, normalt läge).</summary>
        public const float SlipperinessIce            = 0.1f;
        /// <summary>Tröskel under vilken vx sätts till exakt 0 (isig mark, BPower).</summary>
        public const float SlipperinessIceBPower      = 0.08f;


        // ─────────────────────────────────────────────
        // Parallax-bakgrund
        // ─────────────────────────────────────────────
        public const float ParallaxScrollSky = 0.10f;  // Nästan statisk himmel — ger djup av avlägsen horisont
        public const float ParallaxScrollMid = 0.30f;  // Rör sig tydligt men märkbart långsammare än tiles (1.0)


        // ─────────────────────────────────────────────
        // Stridsvärden
        // ─────────────────────────────────────────────
        public const float KnockbackMultiplierX = 3.0f;
        public const float KnockbackMultiplierY = 2.0f;

        /// <summary>
        /// Nämnare för "tur"-tärningen: chansen för ett lyckoutfall är 1 av detta tal
        /// (t.ex. 1/13 nådchans att överleva en annars dödlig träff). Högre värde = mer sällsynt.
        /// </summary>
        public const int LuckyChanceDenominator = 13;
    }
}
