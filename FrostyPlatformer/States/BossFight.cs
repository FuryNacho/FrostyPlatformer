#nullable enable
using System;
using System.Linq;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Slutbossens strid: spegeln, svärmen, jätten med istapparna, acceptansen och stridens ljud.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Utbruten medhjälpare till GameplayState (SRP)
    ///
    /// MOTIVERING:
    /// Bossen var nästan hälften av GameplayState, fast den bara finns på en enda bana.
    /// Här ligger allt som får bossens delar att dyka upp, agera och försvinna. Vilken akt som
    /// pågår och bossens hälsa ägs av BossPhaseController.
    ///
    /// ANVÄNDNING:
    /// Skapas av GameplayState och lever lika länge, alltså en omgång. Start() körs när banan är
    /// en boss-arena, Update() varje logiksteg efter objekt-loopen och HandleStomp() vid varje stamp.
    /// Slumpen delas med GameplayState: ändras ordningen på dragningarna så ändras hela omgången.
    /// </remarks>
    internal sealed class BossFight
    {
        private readonly GameServices _services;
        private readonly Random _rng;
        private readonly HeroDamage _heroDamage;

        // Skada bossen tar per lyckad stamp (mirrorHealth 30 / 6 ≈ 5 stamps per akt).
        private const int MirrorStompDamage = 6;

        // Akt 1: bossen ligger idle vid spawn och vaknar när hjälten flyttar sig. Annars gäller två tider:
        // Spelaren rör inte kontrollen. Användaren har bestämt att cirka 4 s ska gälla. Talet ger samma logiksteg
        // vid 60 fps (222) som när vingflaxets lyft väckte bossen, med 0,6 stegs marginal mot flyttalsfel.
        // Regeln räknar själv, så att ändringar i flaxet inte ändrar bossen.
        private const float BossWakeNoInputSeconds = 3.69f;
        // Senast, även om spelaren håller en knapp som inte flyttar hjälten.
        private const float BossWakeLatestSeconds = 13f;
        private bool _bossAwake;
        private float _bossWaitTimer;      // hela väntan
        private float _bossNoInputTimer;   // tid sedan spelaren senast rörde kontrollen
        private float _heroSpawnPx;
        private float _heroSpawnPy;

        // Ljud: bossaktens värde förra framen — för att upptäcka akt-skiften och spela övergångs-stinger.
        private BossAct _prevBossAct;
        private float   _act4MusicDelay;   // >0 = räknar ner till att akt 4-temat tonar in (armeras vid akt 3→4)

        // Akt 2 — svärmen. Skada på svärm-baren per dödad kopia (swarmHealth 24 / 4 = 6 kopior
        // att stampa). SwarmTargetAlive = hur många kopior som svärmar samtidigt; nya spawnar
        // tills baren töms. Spawn-flaggan växlar sida så de kommer från båda håll.
        private const int SwarmStompDamage = 4;
        private const int SwarmTargetAlive = 4;
        private int _swarmSpawnFlip;

        // Crescendo mot slutet: när det är 2 stamp kvar fördubblas svärmen, när det är 1 kvar
        // fördubblas den igen → ett stigande tryck strax innan akten faller. Förstärkningsvågorna
        // kastas in UTSPRITT från EN sida (som en näve slängd från utanför bild), inte alla på en frame.
        private const float SwarmSpawnInterval = 0.16f;   // tid mellan inkastade kopior (utspritt, en i taget)
        private int   _swarmTier;                         // senast nådda crescendo-nivå (0/1/2) → upptäcker nya vågor
        private bool  _waveFromLeft;                      // sida den aktuella förstärkningsvågen kastas in från
        private float _swarmSpawnTimer;                   // tid till nästa inkastade kopia

        // Akt 2→3-övergången är medvetet långsam och sinematisk: efter kaoset ska spelaren hinna inse
        // att den är safe innan det drar igång igen. Sekvensen (fas 1→3) efter sista stompen:
        //   1 Gather  — alla kvarvarande kopior + en svärm EXTRA ofarliga kopior dräller in, faller till
        //               marken och glitchar idle en stund (smälta-att-man-överlevde-beat).
        //   2 Cascade — kopiorna poffar bort en och en i ÖKANDE takt (poff … poff poff … poffpoffpoff).
        //   3 Quiet   — tyst tom arena en stund, sen får akt 3 sakta dra igång (jätte + is grindas).
        private const int   SwarmExitExtra     = 16;     // extra ofarliga kopior som kastas in bara för att poffa
        private const float ExtraSpawnInterval = 0.10f;  // takten de extra kastas in i
        private const float ExitTossY          = 6f;     // höjd de kastas in på vid sidan
        private const float ExitTossUp         = -4.5f;  // liten knuff uppåt → ballistisk båge
        private const float ExitTossSpeedMin   = 4f;     // min sidofart inåt (varieras → sprids över arenan)
        private const float ExitTossSpeedMax   = 8.5f;   // max sidofart inåt (< MaxVelocityX)
        private const float SwarmGatherTime    = 1.6f;   // håll-fas: faller, idle, glitchar
        private const float PoffStartInterval  = 0.55f;  // första gapet i poff-cascaden (långsam start)
        private const float PoffMinInterval    = 0.05f;  // snabbaste poff-takt (svansen: poffpoffpoff)
        private const float PoffAccel          = 0.80f;  // gapet × detta per poff → accelererar
        private const float SwarmQuietTime     = 2.2f;   // tyst tom arena innan akt 3 sakta drar igång
        private const float HazardFirstDelay   = 1.4f;   // isen väntar in en beat efter att jätten klivit fram

        private bool  _swarmActWasActive;  // har svärm-akten faktiskt körts? → exit-sekvensen får bara köra EFTER en riktig akt 2
        private int   _swarmExitPhase;     // 0 ingen, 1 gather/idle, 2 poff-cascade, 3 tyst, 4 klar (akt 3 får starta)
        private float _swarmExitTimer;     // tids-räknare inom aktuell fas
        private int   _extraSpawned;       // hur många extra effekt-kopior som kastats in
        private float _extraSpawnTimer;    // tid till nästa extra kopia
        private float _poffTimer;          // tid till nästa poff i cascaden
        private float _poffInterval;       // nuvarande poff-gap (krymper → accelererar)

        // Akt 3 — jätten. Skada på jätte-baren per lyckad svagpunkts-stamp (giantHealth 40 / 8 = 5
        // stamps). Slam-takten: en näve åt gången; ny efter SlamInterval när föregående är borta.
        private const int GiantStompDamage = 8;
        private const float SlamFirstDelay = 1.5f;
        private const float SlamInterval = 1.4f;
        private float _giantSlamTimer;
        private bool _giantSlamLeftNext;   // växlar vilken arm som slår härnäst
        private bool _giantHasSlammed;     // har jätten slagit näven i marken (arm i Stuck) minst en gång? → grindar istappsregnet
        private int  _lastSlamSurface;     // hjältens yta (nivå) vid förra slaget — för att upptäcka platå-camp
        private bool _hadPrevSlam;         // har minst ett slag skett? (annars finns inget att jämföra mot)

        // v14-kroppen är 10 tiles bred (giant_body-arket är 160px). Förankringspunkt (övre vänstra)
        // centreras i arenan; py finjusteras vid look-test så fötterna landar nära golvet.
        internal const int GiantWidthTiles = 10;
        internal const float GiantAnchorY = 5.5f;   // bossens övre-vänstra ankare (finjusteras vid look-test)
        internal const float GiantNudgeX = 0.5f;    // liten höger-nudge (arenan ej helt symmetrisk); look-test

        // Akt 3-intro: energibolls-effekt som jätten materialiseras ur (skapas i ManageGiant).
        private GiantMaterialization? _giantMaterialize;

        // Bryggan akt 3→4: jätten rasar (kollaps) + en kort vit blixt (falsk seger).
        private const float CollapseFlashDur = 0.12f;
        private float _giantCollapseFlash;

        // Akt 4 — Spegeln. Vinst = gå in i din spegelbild på marken; stamp straffar dig själv.
        private bool _acceptanceStaged;
        // Slut-övergången (boss poffar + vit cirkel sväljer arenan) — skapas när vinsten triggats.
        private BossFinaleTransition? _finale;

        // Akt 3 — istappar. Normalt faller is BARA som en skur strax efter varje näv-nedslag (bundet
        // till jätten), spridd i området KRING nedslaget men med en dödzon så själva näven går att
        // stampa. Det jämna bakgrundsregnet på timer slås PÅ först när bara ett stomp på näven återstår
        // (svårare på upploppet, när man nästan vunnit).
        private const float IcicleInterval = 1.0f;
        private const float SlamBurstDelay    = 0.18f; // fördröjning efter nedslaget innan skuren börjar
        private const float SlamBurstSpacing  = 0.12f; // gap mellan skurens istappar
        private const int   SlamBurstDeadZone = 2;     // istapparna landar MINST så här långt från näven (plats att stampa)
        private const int   SlamBurstSpread   = 9;     // ...och som mest så här långt bort (bred spridning)
        // Antalet istappar per nedslag är randomiserat och ökar med skadan som getts bossen — se SlamBurstRange.
        private float _icicleTimer;
        private int   _slamBurstRemaining;            // istappar kvar att släppa i pågående skur
        private float _slamBurstTimer;                // tid till nästa skur-istapp
        private float _slamImpactX;                   // kolumn nedslaget skedde i (skuren biasar hit)

        public BossFight(GameServices services, Random rng, HeroDamage heroDamage)
        {
            _services = services;
            _rng = rng;
            _heroDamage = heroDamage;
        }

        /// <summary>Slut-övergången, eller null när den inte pågår. Ritas av BossFightRenderer.</summary>
        public BossFinaleTransition? Finale => _finale;

        /// <summary>Jättens energiboll, eller null när den inte pågår. Ritas av BossFightRenderer.</summary>
        public GiantMaterialization? GiantMaterialize => _giantMaterialize;

        /// <summary>Tid kvar (sekunder) av den vita blixten när jätten rasar. Ritas av GameplayState.</summary>
        public float GiantCollapseFlash => _giantCollapseFlash;

        /// <summary>Börjar striden: bossmusik, ny fas-controller och en boss som väntar på hjälten.</summary>
        public void Start(GameContext context)
        {
            _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundGame);
            // Bossong (bossmusiken) gäller akt 1–3. ManageBossAudio byter till acceptans-temat i akt 4.
            if (!_services.Audio.IsPlaying(Global.GlobalNamespace.SoundRef.BGSoundFinalStage))
                _services.Audio.Play(Global.GlobalNamespace.SoundRef.BGSoundFinalStage);

            // Slutboss-arena: varje ny omgång får en egen fas-controller. Rensas på världskartan.
            // Dev: BossStartAct hoppar in i en senare akt direkt (default Mirror = hela striden).
            context.BossPhase = new BossPhaseController(startAct: DevConfig.BossStartAct);

            // Akt 1: bossen ligger idle tills hjälten tar initiativet. Spara spawn-läget
            // så vi kan upptäcka första rörelsen; dev-hopp förbi akt 1 vaknar direkt.
            _bossAwake = DevConfig.BossStartAct != BossAct.Mirror;
            _bossWaitTimer = 0f;
            _bossNoInputTimer = 0f;
            _heroSpawnPx = context.Player!.px;
            _heroSpawnPy = context.Player!.py;

            // Utgå från startakten så första framen inte felaktigt tolkas som ett akt-skifte
            // och spelar en övergångs-stinger.
            _prevBossAct = context.BossPhase.CurrentAct;
        }

        /// <summary>Driver striden ett logiksteg framåt. Körs efter objekt-loopen.</summary>
        public void Update(GameContext context, float elapsed)
        {
            ManageMirror(context, elapsed);

            // Akt 2: håll svärmen vid liv (eller lös upp kvarvarande kopior efter akten).
            ManageSwarm(context, elapsed);

            // Akt 3: visa jätten + driv näv-slammen (eller städa bort efter akten).
            if (_giantCollapseFlash > 0f) _giantCollapseFlash -= elapsed;
            ManageGiant(context, elapsed);

            // Akt 3: istappsregn (anti-camp-hazard).
            ManageHazards(context, elapsed);

            // Akt 4: acceptans — gå-mot-henne-vinsten.
            ManageAcceptance(context, elapsed);

            // Ljud: markera akt-skiften med stingers och tona in akt 4-temat (fördröjt).
            ManageBossAudio(context, elapsed);
        }

        // ── Stamp på bossens delar ─────────────────────────────────────────────────
        /// <summary>
        /// Tar hand om en stamp på spegeln, en svärm-kopia eller jättens näve.
        /// </summary>
        /// <param name="opensJumpWindow">Sant om träffen ger hjälten chans till ett extra hopp.</param>
        /// <returns>Sant om <paramref name="victim"/> hör till bossen (även när stampen inte bet).</returns>
        public bool HandleStomp(Creature assailant, Creature victim, GameContext context, out bool opensJumpWindow)
        {
            opensJumpWindow = false;

            // Spegel-Scarlet: stamp dränerar boss-baren (controllern), inte hennes egen Health.
            if (victim is DynamicCreatureMirrorScarlet scarlet)
            {
                // Akt 4: hon är icke-solid → hit når ingen stamp (stamp hanteras i ManageAcceptance).
                if (!scarlet.IsAttackable) return true;
                context.BossPhase?.TakeHit(MirrorStompDamage);
                scarlet.OnStomped(assailant.px);
                return true;
            }

            // Svärm-kopia (akt 2): ett tramp dödar kopian OCH dränerar svärm-baren.
            if (victim is DynamicCreatureSwarmCopy)
            {
                if (!victim.IsAttackable) return true;
                context.BossPhase?.TakeHit(SwarmStompDamage);
                victim.Health = 0; victim.Redundant = true; victim.RemoveCount = 1;
                opensJumpWindow = true;

                // Var detta sista stampet (akten lämnade Swarm)? Avväpna ALLA kvarvarande kopior i
                // SAMMA frame så ingen kan skada hjälten efter segern — konsekvent, hela svärmen på en
                // gång. ManageSwarm startar deras synliga glitch-out direkt efteråt (inga frysta statyer).
                if (context.BossPhase != null && context.BossPhase.CurrentAct != BossAct.Swarm)
                    foreach (var o in context.ActiveObjects)
                        if (o is DynamicCreatureSwarmCopy other && !other.Redundant)
                        { other.IsAttackable = false; other.SolidVsDynamic = false; }
                return true;
            }

            // Jättens arm (akt 3): stamp räknas BARA när svagpunkten är exponerad (Stuck).
            if (victim is DynamicCreatureGiantArm arm)
            {
                if (arm.Phase != GiantArmPhase.Stuck || !arm.IsAttackable) return true;
                context.BossPhase?.TakeHit(GiantStompDamage);
                arm.OnStomped();
                opensJumpWindow = true;
                return true;
            }

            return false;
        }

        // ── Akt 1: spegel-hantering ────────────────────────────────────────────────
        private void ManageMirror(GameContext context, float elapsed)
        {
            // Akt 1: spegel-Scarlet är aktiv bara under Mirror-akten (svärm/jätte byggs i fas 4–5).
            // Argt läge när akt-hälsan är låg → snabbare, tätare/slumpigare språng. När Mirror-akten
            // är slut glitchar hon ut ur arenan (BeginExit, idempotent) — kroppen behålls dold för
            // akt 4 men syns inte under svärmen/jätten.
            if (context.BossPhase != null)
            {
                bool mirrorAct = context.BossPhase.CurrentAct == BossAct.Mirror;
                bool angry = context.BossPhase.BossMaxHealth > 0 &&
                             context.BossPhase.BossHealth <= context.BossPhase.BossMaxHealth * 0.4f;

                // Akt 1: bossen ligger idle tills någon av väckningsreglerna slår till.
                if (mirrorAct && !_bossAwake && context.Player != null)
                    UpdateWakeUp(context.Player, elapsed);

                foreach (var o in context.ActiveObjects)
                    if (o is DynamicCreatureMirrorScarlet ms)
                    {
                        ms.Active = mirrorAct && _bossAwake;
                        ms.Angry = angry;
                        // Akt 1→2: animerad glitch-exit. Akt 3 (Giant): säkerställ att hon är borta —
                        // normalt redan dold via exiten, men vid dev-start direkt i Giant har den aldrig
                        // skett, så göm henne direkt. (Akt 4 återanvänder kroppen → rör henne inte där.)
                        if (context.BossPhase.CurrentAct == BossAct.Swarm)
                            ms.BeginExit();
                        else if (context.BossPhase.CurrentAct == BossAct.Giant && !ms.Accepting)
                            ms.Vanish();
                    }
            }
        }

        /// <summary>Väcker bossen när hjälten flyttat sig, eller när någon av väntetiderna gått ut.</summary>
        private void UpdateWakeUp(DynamicGameObject hero, float elapsed)
        {
            _bossWaitTimer += elapsed;

            // Utan fokus läses inte kontrollen, så då står räkningen still.
            var input = _services.Input;
            if (input.IsWindowFocused)
                _bossNoInputTimer = input.IsIdle && !input.IsAnyKeyPressed ? _bossNoInputTimer + elapsed : 0f;

            bool heroMoved = Math.Abs(hero.px - _heroSpawnPx) > 0.05f ||
                             Math.Abs(hero.py - _heroSpawnPy) > 0.05f;
            _bossAwake = heroMoved
                         || _bossNoInputTimer >= BossWakeNoInputSeconds
                         || _bossWaitTimer >= BossWakeLatestSeconds;
        }

        // ── Akt 2: svärm-hantering ─────────────────────────────────────────────────
        /// <summary>
        /// Hur många svärm-kopior som ska vara i luften givet boss-barens hälsa — crescendo mot slutet:
        /// fördubblas vid 2 stamp kvar, fördubblas igen vid 1 stamp kvar. Ren funktion (testbar).
        /// </summary>
        internal static int CurrentSwarmTarget(int bossHealth)
        {
            if (bossHealth <= SwarmStompDamage)     return SwarmTargetAlive * 4;   // 1 stamp kvar
            if (bossHealth <= SwarmStompDamage * 2) return SwarmTargetAlive * 2;   // 2 stamp kvar
            return SwarmTargetAlive;
        }

        /// <summary>
        /// Driver svärmen (akt 2): så länge BossPhaseController är i Swarm-akten hålls
        /// <see cref="CurrentSwarmTarget"/> kopior vid liv (nya spawnar in när någon stampats),
        /// med ett crescendo mot slutet. När akten vinns kör en sinematisk övergång (fas-maskin):
        /// idle-glitch på marken → accelererande poff-cascade → tyst paus, innan akt 3 sakta drar
        /// igång. Körs efter objekt-loopen så listan kan muteras säkert.
        /// </summary>
        private void ManageSwarm(GameContext context, float elapsed)
        {
            if (context.BossPhase == null) return;

            bool swarmAct = context.BossPhase.CurrentAct == BossAct.Swarm &&
                            context.BossPhase.Outcome == BossOutcome.Ongoing;

            if (swarmAct)
            {
                // I akten: markera att svärmen körts + nollställ exit-sekvensen (en framtida seger
                // ska kunna dra igång den igen).
                _swarmActWasActive = true;
                _swarmExitPhase = 0;

                // Vänta in akt 1-bossens glitch-exit innan svärmen droppar in: en kort beat med
                // tom arena ger tydlig separation mellan akterna (annars överlappar de visuellt).
                if (context.ActiveObjects.Any(o => o is DynamicCreatureMirrorScarlet ms && ms.ExitInProgress))
                    return;

                int bossHealth = context.BossPhase.BossHealth;

                // Crescendo-nivå: 0 normalt, 1 vid 2 stamp kvar, 2 vid 1 stamp kvar. När en NY nivå
                // nås startar en förstärkningsvåg som kastas in från EN sida (växlar mellan vågorna)
                // — som en jätte utanför bild som slänger in en näve kopior på en horisontell rad.
                int tier = bossHealth <= SwarmStompDamage ? 2 : bossHealth <= SwarmStompDamage * 2 ? 1 : 0;
                if (tier != _swarmTier)
                {
                    if (tier > 0) _waveFromLeft = (_swarmSpawnFlip++ & 1) == 0;
                    _swarmTier = tier;
                }

                // Fyll på mot målantalet, men UTSPRITT — en kopia i taget med mellanrum, inte hela
                // vågen på en frame. Crescendo-vågorna (tier > 0) kommer alla från vågens sida;
                // baspåfyllningen växlar sida som vanligt.
                int target = CurrentSwarmTarget(bossHealth);
                int alive  = context.ActiveObjects.Count(o => o is DynamicCreatureSwarmCopy c && c.Health > 0);
                if (_swarmSpawnTimer > 0f) _swarmSpawnTimer -= elapsed;
                if (alive < target && _swarmSpawnTimer <= 0f)
                {
                    bool fromLeft = tier > 0 ? _waveFromLeft : (_swarmSpawnFlip++ & 1) == 0;
                    context.ActiveObjects.Add(MakeSwarmCopy(context, fromLeft));
                    _swarmSpawnTimer = SwarmSpawnInterval;
                }
                return;
            }

            // Akt 1 (Mirror) eller tidigare → nollställ exit-state (ren körning/replay) och gör INGET.
            // Annars triggades den sinematiska övergången (extra glitch-kopior!) redan under akt 1.
            if (context.BossPhase.CurrentAct == BossAct.Mirror)
            {
                _swarmActWasActive = false;
                _swarmExitPhase = 0;
                return;
            }

            // Efter svärm-akten (Giant/Acceptance/Resolved): kör exit-sekvensen EN gång — men bara om
            // svärmen faktiskt har körts (annars t.ex. dev-start direkt i akt 3 → ingen falsk exit).
            if (!_swarmActWasActive) return;

            // ── Akt 2 vunnen → sinematisk övergång (fas-maskin) ──
            switch (_swarmExitPhase)
            {
                case 0: BeginSwarmExit(context);                 break;   // precis vunnit → starta sekvensen
                case 1: UpdateSwarmGather(context, elapsed);     break;   // dräll in extra + håll idle-glitch
                case 2: UpdateSwarmPoffCascade(context, elapsed); break;  // accelererande poff-cascade
                case 3:                                                   // tyst tom arena, sen får akt 3 starta
                    _swarmExitTimer -= elapsed;
                    if (_swarmExitTimer <= 0f) _swarmExitPhase = 4;
                    break;
            }
        }

        /// <summary>Sant medan svärmens akt 2→3-övergång pågår (idle-glitch, poff-cascade eller den
        /// tysta pausen) — både jätten och istappsregnet väntar in detta innan akt 3 sakta drar igång.</summary>
        private bool SwarmExitInProgress => _swarmExitPhase >= 1 && _swarmExitPhase <= 3;

        // Fas 0→1: alla kvarvarande kopior blir ofarliga och slutar jaga; de glitchar FÖRST när de
        // landat (de som är i luften faller klart innan dess).
        private void BeginSwarmExit(GameContext context)
        {
            foreach (var o in context.ActiveObjects)
                if (o is DynamicCreatureSwarmCopy c && !c.Redundant)
                    c.BeginExit();

            _extraSpawned    = 0;
            _extraSpawnTimer = 0f;
            _swarmExitTimer  = SwarmGatherTime;
            _swarmExitPhase  = 1;
        }

        // Fas 1 (Gather): dräll in extra OFARLIGA kopior bara för effekt medan håll-timern löper.
        private void UpdateSwarmGather(GameContext context, float elapsed)
        {
            if (_extraSpawned < SwarmExitExtra)
            {
                _extraSpawnTimer -= elapsed;
                if (_extraSpawnTimer <= 0f)
                {
                    context.ActiveObjects.Add(MakeExitCopy(context));
                    _extraSpawned++;
                    _extraSpawnTimer = ExtraSpawnInterval;
                }
            }

            _swarmExitTimer -= elapsed;
            if (_swarmExitTimer <= 0f)
            {
                _poffInterval   = PoffStartInterval;
                _poffTimer      = _poffInterval;
                _swarmExitPhase = 2;
            }
        }

        // Fas 2 (Cascade): poffa bort en slumpvis kopia, krymp intervallet → accelererande poff-band.
        // Poffar BARA kopior som faktiskt landat och börjat glitcha — aldrig en som fortfarande bågar in.
        private void UpdateSwarmPoffCascade(GameContext context, float elapsed)
        {
            var all = context.ActiveObjects.OfType<DynamicCreatureSwarmCopy>()
                             .Where(c => !c.Redundant).ToList();
            if (all.Count == 0)
            {
                _swarmExitTimer = SwarmQuietTime;
                _swarmExitPhase = 3;
                return;
            }

            var glitching = all.Where(c => c.IsGlitchingOut).ToList();
            if (glitching.Count == 0) return;   // alla kvar är fortfarande på väg ner → vänta in dem

            _poffTimer -= elapsed;
            if (_poffTimer <= 0f)
            {
                glitching[_rng.Next(glitching.Count)].Poff();
                _services.Audio.Play(Global.GlobalNamespace.SoundRef.PoffSmall);
                _poffInterval = Math.Max(PoffMinInterval, _poffInterval * PoffAccel);
                _poffTimer    = _poffInterval;
            }
        }

        // Extra effekt-kopia: KASTAS in i en ballistisk båge från en sida (som av en jätte utanför bild),
        // ofarlig. Varierad sidofart sprider dem över arenan; de glitchar först när de landat.
        private DynamicCreatureSwarmCopy MakeExitCopy(GameContext context)
        {
            int w = context.CurrentLevel?.Width ?? 36;
            bool fromLeft = _rng.Next(2) == 0;
            float x = fromLeft ? 1f : w - 2f;
            var c = new DynamicCreatureSwarmCopy { px = x, py = ExitTossY };
            float speed = ExitTossSpeedMin + (float)_rng.NextDouble() * (ExitTossSpeedMax - ExitTossSpeedMin);
            c.vx = (fromLeft ? 1f : -1f) * speed;   // hög sidofart inåt
            c.vy = ExitTossUp;                      // liten knuff uppåt → båge
            c.BeginExit();
            return c;
        }

        // Skapar en kopia vid en arenakant (sida vald av anroparen) nära taket, med en liten
        // inåt-knuff så den läser som inkastad från sidan innan jakten tar över.
        private DynamicCreatureSwarmCopy MakeSwarmCopy(GameContext context, bool fromLeft)
        {
            int w = context.CurrentLevel?.Width ?? 36;
            float x    = fromLeft ? 2f : w - 3f;
            float toss = fromLeft ? 3f : -3f;
            return new DynamicCreatureSwarmCopy { px = x, py = 2f, vx = toss };
        }

        // ── Akt 3: jätte-hantering ─────────────────────────────────────────────────
        /// <summary>
        /// Intervall (min..max, inklusive) för hur många istappar ett näv-nedslag släpper, som funktion
        /// av hur mycket skada som getts jätten: mer skada → fler istappar. Ren funktion (testbar).
        /// 0 skada → 1–2; ≥1/3 given → 2–3; ≥2/3 given → 2–4.
        /// </summary>
        internal static (int lo, int hi) SlamBurstRange(int bossHealth, int bossMaxHealth)
        {
            float dealt = bossMaxHealth > 0 ? 1f - (float)bossHealth / bossMaxHealth : 0f;
            if (dealt >= 2f / 3f) return (2, 4);
            if (dealt >= 1f / 3f) return (2, 3);
            return (1, 2);
        }

        /// <summary>
        /// Hur länge näven ligger planterad (Stuck, stampbar) i sekunder, som funktion av bossens
        /// KVARVARANDE hälsa — tre steg som ökar pressen mot slutet: översta tredjedelen 3s, mitten
        /// 1.5s, sista tredjedelen 1s. Ren funktion (testbar utan hårdvara).
        /// </summary>
        internal static float StuckSecondsForHealth(int bossHealth, int bossMaxHealth)
        {
            float remaining = bossMaxHealth > 0 ? (float)bossHealth / bossMaxHealth : 1f;
            if (remaining > 2f / 3f) return 3.0f;
            if (remaining > 1f / 3f) return 1.5f;
            return 1.0f;
        }

        // Slumpar antalet istappar för ETT nedslag givet aktuell jätte-hälsa (se SlamBurstRange).
        private int SlamBurstCount(int bossHealth, int bossMaxHealth)
        {
            var (lo, hi) = SlamBurstRange(bossHealth, bossMaxHealth);
            return _rng.Next(lo, hi + 1);
        }

        /// <summary>
        /// Driver jättens närvaro (akt 3): visar EN jätte centrerad i arenan så länge
        /// BossPhaseController är i Giant-akten, och städar bort den annars. Körs efter
        /// objekt-loopen så listan kan muteras säkert. Ritas först (Insert(0)) så kroppen
        /// hamnar bakom hjälten.
        /// </summary>
        private void ManageGiant(GameContext context, float elapsed)
        {
            if (context.BossPhase == null) return;

            bool giantAct = context.BossPhase.CurrentAct == BossAct.Giant &&
                            context.BossPhase.Outcome == BossOutcome.Ongoing;

            if (!giantAct)
            {
                _giantHasSlammed = false;   // nästa giant-akt börjar utan registrerat slag (replay/akt-byte)
                _hadPrevSlam = false;       // ...och utan ett föregående slag att jämföra mot (hammar-beslut)
                _giantMaterialize = null;   // ...och utan en pågående materialisering

                // Bryggan till akt 4: jätten GÅS SÖNDER (kollaps + vit blixt) i stället för att
                // bara försvinna. Armarna snäpps av i blixten; huvudet smulas och tas bort självt.
                var g = context.ActiveObjects.OfType<DynamicCreatureGiant>().FirstOrDefault(x => !x.Redundant);
                if (g != null && !g.IsCollapsing)
                {
                    g.BeginCollapse();
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.GiantCollapse);
                    _giantCollapseFlash = CollapseFlashDur;
                    foreach (var o in context.ActiveObjects)
                        if (o is DynamicCreatureGiantArm a && !a.Redundant)
                        { a.Health = 0; a.Redundant = true; a.RemoveCount = 1; }
                }
                return;
            }

            var giant = context.ActiveObjects.OfType<DynamicCreatureGiant>().FirstOrDefault(g => !g.Redundant);

            // Driv materialiserings-effekten om den är igång — även efter att jätten spawnat, så
            // energibollen hinner kollapsa bakom henne. Nollställs när hela effekten spelat klart.
            if (_giantMaterialize != null)
            {
                _giantMaterialize.Update(elapsed);
                if (_giantMaterialize.IsComplete) _giantMaterialize = null;
            }

            // Spawna jätten (huvud) + två armar (en per axel) en gång.
            if (giant == null)
            {
                // Vänta in hela akt 2→3-övergången (idle-glitch + poff-cascade + tyst paus) innan jätten.
                if (SwarmExitInProgress) return;

                // Materialisering: bygg upp energibollen FÖRST; jätten spawnar när bollen laddat klart.
                // Portal-/materialiseringsljudet spelas exakt en gång, när effekten föds (~1.3s, i takt med den).
                if (_giantMaterialize == null)
                {
                    _giantMaterialize = new GiantMaterialization();
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.GiantArrive);
                }
                if (!_giantMaterialize.SpawnReady) return;

                var map = context.CurrentLevel!;
                float gx = (map.Width - GiantWidthTiles) / 2f + GiantNudgeX;   // centrerad + liten höger-nudge
                giant = new DynamicCreatureGiant { px = gx, py = GiantAnchorY };
                // Kroppen läggs främst (index 0) = bakom allt annat; armarna direkt efter så
                // nävarna ritas FRAMFÖR kroppen — men fortfarande före (bakom) hjälten.
                context.ActiveObjects.Insert(0, giant);

                float shoulderY = GiantAnchorY + 3.4f;           // torso-ovankantens nivå (axel-fästen)
                // Axlarna sitter vid torsons övre hörn (v14: ~x48 / ~x112 → gx+3 / gx+7).
                var left = new DynamicCreatureGiantArm();
                left.Configure(gx + 3f, shoulderY, true, giant, map);
                var right = new DynamicCreatureGiantArm();
                right.Configure(gx + 7f, shoulderY, false, giant, map);
                context.ActiveObjects.Insert(1, left);
                context.ActiveObjects.Insert(2, right);

                _giantSlamTimer = SlamFirstDelay;
                return;
            }

            var arms = context.ActiveObjects.OfType<DynamicCreatureGiantArm>().Where(a => !a.Redundant).ToList();
            if (arms.Count == 0) return;

            // Latcha första gången en näve faktiskt slagit i marken (arm i Stuck) → grindar istappsregnet.
            if (!_giantHasSlammed && arms.Any(a => a.Phase == GiantArmPhase.Stuck))
                _giantHasSlammed = true;

            // Varje nedslag (engångs-signal per arm) → schemalägg en extra is-skur nära nedslaget.
            // Antalet är slumpat och ökar med skadan som getts jätten (SlamBurstRange).
            foreach (var a in arms)
                if (a.ConsumeSlamLanded())
                {
                    // Näven slog i marken → tungt nedslags-ljud (hammarslaget får den tyngre varianten).
                    _services.Audio.Play(a.IsHammer
                        ? Global.GlobalNamespace.SoundRef.SlamHammer
                        : Global.GlobalNamespace.SoundRef.SlamImpact);
                    _slamBurstRemaining = SlamBurstCount(context.BossPhase.BossHealth, context.BossPhase.BossMaxHealth);
                    _slamBurstTimer     = SlamBurstDelay;
                    _slamImpactX        = a.ImpactX;
                }

            // En arm slår åt gången; växla sida. Räkna ned bara när båda armarna vilar.
            if (!arms.Any(a => a.IsSlamming))
            {
                _giantSlamTimer -= elapsed;
                if (_giantSlamTimer <= 0f)
                {
                    var next = arms.FirstOrDefault(a => a.IsLeft == _giantSlamLeftNext) ?? arms[0];

                    // Hammarslag om hjälten CAMPAR på en plattform: står på en plattform (ovanför
                    // huvudgolvet) OCH på samma nivå som vid förra slaget. Tvingar ner hjälten → bryter
                    // platå-loopen. På golvet (eller efter att ha bytt nivå) blir det vanligt rakt slag.
                    var player = context.Player!;
                    var map    = context.CurrentLevel!;
                    int heroSurface = SurfaceUnderHero(player, map);
                    int floorTop    = FloorTopForColumn(map, Math.Clamp((int)Math.Round(player.px), 0, map.Width - 1));
                    bool onPlatform = heroSurface < floorTop;
                    bool hammer     = onPlatform && _hadPrevSlam && heroSurface == _lastSlamSurface;

                    next.StuckSeconds = StuckSecondsForHealth(context.BossPhase.BossHealth, context.BossPhase.BossMaxHealth);
                    next.TriggerSlam(hammer);
                    _giantSlamLeftNext = !_giantSlamLeftNext;
                    _giantSlamTimer = SlamInterval;
                    _lastSlamSurface = heroSurface;
                    _hadPrevSlam = true;
                }
            }
        }

        // Ytan (rad) DIREKT under hjälten i hjältens kolumn — golv eller plattformstopp. Används för att
        // avgöra hjältens "nivå" (camp-detektering för hammarslag).
        private static int SurfaceUnderHero(DynamicGameObject player, IMapData map)
        {
            int tx = Math.Clamp((int)Math.Round(player.px), 0, map.Width - 1);
            int sy = (int)player.py + 1;
            while (sy < map.Height && !map.GetSolid(tx, sy)) sy++;
            return sy;
        }

        // ── Akt 3: istappsregn ─────────────────────────────────────────────────────
        /// <summary>
        /// Släpper telegraferade istappar i slumpade kolumner under Giant-akten (anti-camp).
        /// Städar bort kvarvarande istappar när akten är över. Körs efter objekt-loopen.
        /// </summary>
        private void ManageHazards(GameContext context, float elapsed)
        {
            if (context.BossPhase == null) return;

            bool giantAct = context.BossPhase.CurrentAct == BossAct.Giant &&
                            context.BossPhase.Outcome == BossOutcome.Ongoing;

            if (!giantAct)
            {
                foreach (var o in context.ActiveObjects)
                    if (o is DynamicCreatureBossIcicle ic && !ic.Redundant)
                    { ic.Health = 0; ic.Redundant = true; ic.RemoveCount = 1; }
                return;
            }

            // Ljud: whoosh när en istapp börjar falla, splitter när den krossas. Körs före spawn-grinden
            // så redan fallande istappar låter även medan nya inte släpps (Play() är ändå idempotent).
            foreach (var o in context.ActiveObjects)
                if (o is DynamicCreatureBossIcicle ic && !ic.Redundant)
                {
                    if (ic.ConsumeFell())    _services.Audio.Play(Global.GlobalNamespace.SoundRef.IceWhoosh);
                    if (ic.ConsumeShatter()) _services.Audio.Play(Global.GlobalNamespace.SoundRef.IceShatter);
                }

            // Akt 3 ska dra igång SAKTA, och istappsregnet är BUNDET till jätten: inga istappar förrän
            // (a) hela svärm-övergången är klar OCH (b) jätten slagit näven i marken minst en gång. Sedan
            // väntar första istappen in en beat (HazardFirstDelay) efter det första slaget.
            if (SwarmExitInProgress || !_giantHasSlammed) { _icicleTimer = HazardFirstDelay; return; }

            // Extra is-skur strax efter varje näv-nedslag — i området KRING nedslaget, men minst
            // SlamBurstDeadZone kolumner bort åt något håll så själva näven går att stampa.
            if (_slamBurstRemaining > 0)
            {
                _slamBurstTimer -= elapsed;
                if (_slamBurstTimer <= 0f)
                {
                    int dist = _rng.Next(SlamBurstDeadZone, SlamBurstSpread + 1);
                    int bx   = (int)Math.Round(_slamImpactX) + dist * (_rng.Next(2) == 0 ? -1 : 1);
                    SpawnIcicle(context, bx);
                    _slamBurstRemaining--;
                    _slamBurstTimer = SlamBurstSpacing;
                }
            }

            // Bakgrundsregn (timer): slås PÅ först när bara ett stomp på näven återstår — svårare
            // precis på upploppet (när man nästan vunnit).
            bool lastStompLeft = context.BossPhase.BossHealth <= GiantStompDamage;
            if (lastStompLeft)
            {
                _icicleTimer -= elapsed;
                if (_icicleTimer <= 0f)
                {
                    int tx = _rng.Next(2, Math.Max(3, context.CurrentLevel!.Width - 2));
                    SpawnIcicle(context, tx);
                    _icicleTimer = IcicleInterval;
                }
            }
        }

        // Spawnar en istapp i kolumn tx (klampad inom arenan) med markören ovanpå golvet i den kolumnen.
        private void SpawnIcicle(GameContext context, int tx)
        {
            var map = context.CurrentLevel!;
            tx = Math.Clamp(tx, 2, Math.Max(2, map.Width - 3));
            float markerY = FloorTopForColumn(map, tx) - 1f;
            var icicle = new DynamicCreatureBossIcicle();
            icicle.Configure(tx, markerY);
            context.ActiveObjects.Add(icicle);
        }

        // Golvets ovansida i en kolumn (skannar nedifrån upp → huvudgolvet, ignorerar hyllor).
        private static int FloorTopForColumn(IMapData map, int tx)
        {
            tx = Math.Clamp(tx, 0, map.Width - 1);
            int y = map.Height - 1;
            while (y >= 0 && map.GetSolid(tx, y)) y--;
            return y + 1;
        }

        // ── Boss-ljud: akt-övergångar ──────────────────────────────────────────────
        /// <summary>
        /// Markerar slutbossens akt-skiften med en kort stinger — och låter musiken dö när akt 4
        /// (Acceptans) börjar (kontrast → tystnad, FINAL_BOSS_PLAN §6). Körs varje frame efter att
        /// akt-logiken kört; akten flippas i BossPhaseController vid det dräpande stampet, så vi
        /// upptäcker skiftet genom att jämföra mot förra framens akt. Distinkta stingers per övergång.
        /// </summary>
        private void ManageBossAudio(GameContext context, float elapsed)
        {
            var bp = context.BossPhase;
            if (bp == null) return;

            // Fördröjd insättning av akt 4-temat: låt tystnaden efter jätten andas innan det tonar in.
            if (_act4MusicDelay > 0f)
            {
                _act4MusicDelay -= elapsed;
                if (_act4MusicDelay <= 0f &&
                    !_services.Audio.IsPlaying(Global.GlobalNamespace.SoundRef.BGSoundAcceptance))
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.BGSoundAcceptance);
            }

            if (bp.CurrentAct == _prevBossAct) return;

            _prevBossAct = bp.CurrentAct;
            switch (bp.CurrentAct)
            {
                case BossAct.Swarm:                                   // akt 1 → 2
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.ActSting1);
                    // Spegel-Scarlet glitchar ur arenan samma stund (BeginExit i ManageMirror) → hennes upplösnings-ljud.
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.GlitchDissolve);
                    break;
                case BossAct.Giant:                                   // akt 2 → 3
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.ActSting2);
                    break;
                case BossAct.Acceptance:                              // akt 3 → 4: sting → bossong dör → upptakt sväller ur tystnaden → temat loopar efter Act4MusicDelaySeconds
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.ActSting3);
                    _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundFinalStage);
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.BGSoundAcceptanceIntro);   // build-up (en gång, ej loop)
                    _act4MusicDelay = GameConstants.Act4MusicDelaySeconds;
                    break;
            }
        }

        // ── Akt 4: acceptans ───────────────────────────────────────────────────────
        /// <summary>
        /// Den inverterade finalen: när jätten rasat sätter spegel-Scarlet ihop sig i mitten,
        /// stilla. Att GÅ MOT henne (och hålla) fyller närmande-mätaren; stamp backar den (loopen
        /// fortsätter). Full mätare → sammansmältning → EndState. Värmen vänder/regenererar i
        /// controllern. Körs efter objekt-loopen.
        /// </summary>
        private void ManageAcceptance(GameContext context, float elapsed)
        {
            var bp = context.BossPhase;
            if (bp == null) return;
            if (bp.CurrentAct != BossAct.Acceptance && bp.CurrentAct != BossAct.Resolved)
            { _acceptanceStaged = false; return; }

            var scarlet = context.ActiveObjects.OfType<DynamicCreatureMirrorScarlet>().FirstOrDefault();
            if (scarlet == null) return;

            // Vänta tills jätten rasat klart, ställ sedan scenen: hon "sätter ihop sig" i mitten.
            if (!_acceptanceStaged)
            {
                bool giantGone = !context.ActiveObjects.Any(o => o is DynamicCreatureGiant && !o.Redundant);
                if (!giantGone) return;
                StageMirror(context, scarlet);
                _acceptanceStaged = true;
            }

            // Vunnet → filmisk slut-övergång i stället för en hård klippning: bossen glitchar upp,
            // poffar i en pixel-explosion, och en vit cirkel växer ut bakom hjälten och sväljer
            // arenan. Först när övergången spelat klart byter vi till slutskärmen. (Se BossFightRenderer för
            // själva renderingen; BossFinaleTransition äger timing/kurvor.)
            if (bp.Outcome == BossOutcome.PlayerWon)
            {
                _finale ??= new BossFinaleTransition();
                _finale.Update(elapsed);

                // Fas A: driv boss-glitchen upp på plats (garanterat, oavsett merge-geometri).
                if (!_finale.BossPoffed)
                    scarlet.ForceFinaleGlitch(_finale.BossGlitch01);

                // I frame:n då poffen ska ske: göm boss-kroppen (explosionen tar över) + poff-ljud.
                if (_finale.TryConsumePoff())
                {
                    scarlet.PoffFinale();
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.PoffGlitch);
                }

                if (_finale.IsComplete)
                {
                    _services.Settings.ActivePlayer.ShowEnd = true;
                    context.BossPhase = null;
                    _services.StateManager.Transition(new EndState(_services), context);
                }
                return;
            }

            // Spegel-interaktion (Scarlet är icke-solid i akt 4 → hanteras manuellt här):
            var hero = context.Player!;
            bool overlap = Math.Abs(hero.px - scarlet.px) < 0.9f && Math.Abs(hero.py - scarlet.py) < 0.9f;
            if (overlap)
            {
                if (hero.py < scarlet.py - 0.3f && hero.vy > 0f)
                {
                    // Stamp uppifrån = fel väg (den gamla instinkten) → HJÄLTEN tar skada och studsar.
                    _heroDamage.DamageHero(scarlet, (Creature)hero);
                    hero.vy = -5.5f;
                }
                else
                {
                    // All annan kontakt — gå IN i eller hoppa IN i henne, även i luften — räknas som
                    // acceptans → sammansmältning (vinst). Hjälten fryses sedan och faller till marken.
                    bp.ApproachToward(1f);
                }
            }
        }

        // Placerar spegel-Scarlet på den översta ytan (plattform om en finns) på MOTSATT sida
        // från hjälten — aldrig ovanpå dig. Spegel-rörelsen tar sedan över.
        private static void StageMirror(GameContext context, DynamicCreatureMirrorScarlet scarlet)
        {
            var map = context.CurrentLevel!;
            var hero = context.Player!;
            int center = map.Width / 2;
            int sx = hero.px < center ? center + 4 : center - 4;
            sx = Math.Clamp(sx, 2, map.Width - 3);

            int sy = 3;                                   // skanna uppifrån → första ytan (plattform/golv)
            while (sy < map.Height && !map.GetSolid(sx, sy)) sy++;

            scarlet.px = sx; scarlet.py = sy - 1;
            scarlet.vx = 0; scarlet.vy = 0;
            scarlet.Accepting = true;
        }
    }
}
