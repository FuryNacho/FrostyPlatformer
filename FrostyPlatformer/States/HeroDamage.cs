#nullable enable
using System;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Skadan hjälten tar av en träff och energi-regnet som följer.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Utbruten medhjälpare till GameplayState (SRP)
    ///
    /// MOTIVERING:
    /// Både vanliga krockar och slutbossen skadar hjälten. Här ligger uträkningen, knuffen
    /// och energin som sprutar ut på ett ställe, i stället för mitt bland krockarna.
    ///
    /// ANVÄNDNING:
    /// Skapas av GameplayState och lever lika länge, så att regnet fortsätter efter en paus.
    /// DamageHero() körs vid varje träff (även från BossFight) och Update() varje bild.
    /// Slumpen delas med GameplayState: ändras ordningen på dragningarna så ändras hela omgången.
    /// </remarks>
    internal sealed class HeroDamage
    {
        private readonly GameServices _services;
        private readonly Random _rng;

        // Energi-regn vid träff
        private readonly EnergiRainObject _energiRain = new EnergiRainObject();
        private const int SpillPerFrame = 4;

        public HeroDamage(GameServices services, Random rng)
        {
            _services = services;
            _rng = rng;
        }

        /// <summary>Släpper ut fler klot så länge energi-regnet pågår. Körs varje bild efter objekt-loopen.</summary>
        public void Update(GameContext context)
        {
            if (_energiRain.MakeItRain)
                MakeItRainEnergi(context);
        }

        /// <summary>Räknar ut skadan av en träff, knuffar undan den träffade och startar energi-regnet.</summary>
        public void DamageHero(Creature assailant, Creature victim)
        {
            _services.Audio.Play(Global.GlobalNamespace.SoundRef.DamageHero);

            if (victim == null || !victim.IsAttackable) return;


            int count = 0;
            victim.Health = HealthRemainingAfterDamage(assailant.DamageGiven, victim.Health, out count);


            _energiRain.RemainingToSpawn += count;
            _energiRain.StartPosX = victim.px;
            _energiRain.StartPosY = victim.py;
            _energiRain.MakeItRain = true;

            float tx = victim.px - assailant.px;
            float ty = victim.py - assailant.py;
            float d = (float)Math.Sqrt(tx * tx + ty * ty);
            if (d < 1) d = 1f;

            victim.KnockBack(tx / d, ty / d - 1f, 0.3f);

            // Bossar drar sig ur efter att ha gett skada → bryter loop där spelaren annars fastnar
            // i upprepade träffar. Scarlet (akt 1): under en platå. Svärm-kopior (akt 2): hela
            // klungan backar en aning så hjälten kommer loss ur högen.
            if (victim.IsHero)
            {
                if (assailant is DynamicCreatureMirrorScarlet dealer)         dealer.OnDealtDamage(victim.px);
                else if (assailant is DynamicCreatureSwarmCopy swarmDealer)   swarmDealer.OnDealtDamage(victim.px);
                else if (assailant is DynamicCreatureBossIcicle icicle)       icicle.Shatter();   // krossas mot hjälten, som mot marken
                else if (assailant is DynamicCreatureGiantArm arm)            arm.RecoilNow();    // näven studsar tillbaka direkt → ingen mosning
            }

            if (victim.IsHero) victim.SolidVsDynamic = true;
            else victim.OnInteract(assailant);
        }

        private int HealthRemainingAfterDamage(int damageGivenValue, int healthBeforeDamage, out int numberOfEnergyToSpawn)
        {
            int calculatedDamage = CalculateDamage(damageGivenValue, healthBeforeDamage);
            int healthRemaining = healthBeforeDamage - calculatedDamage;
            numberOfEnergyToSpawn = RemainingEnergyToSpawn(calculatedDamage, healthRemaining);
            return healthRemaining;
        }

        private int CalculateDamage(int damageGivenValue, int healthBeforeDamage)
        {
            int calculatedDamage = damageGivenValue;
            if (damageGivenValue >= healthBeforeDamage)
            {
                // Låg hälsa. Kommer troligen dö.
                // Om mer än 1 i hälsa så ska vi ge en liten chans till överlevnad, annars toast. 
                if (healthBeforeDamage > 1)
                {
                    if (IsLucky())
                    {
                        // Låt undkomma med 1 i hälsa.
                        calculatedDamage = (healthBeforeDamage - 1);
                    }
                }

                return calculatedDamage;
            }

            if (healthBeforeDamage <= damageGivenValue * 2)
            {
                // Lite mer hälsa än fienden delar ut. Ge minimum skada PLUS eventuellt lite till. 
                int min = damageGivenValue;
                int max = damageGivenValue + (damageGivenValue / 2);
                calculatedDamage = _rng.Next(min, max);
            }
            else
            {
                // Vanlig skada för relativt hög hälsa.
                int min = damageGivenValue;
                int max = damageGivenValue * 2;
                calculatedDamage = _rng.Next(min, max);
            }

            return calculatedDamage;
        }

        private bool IsLucky()
        {
            // Dra ett tal i [0, LuckyChanceDenominator). Exakt ett utfall räknas som "tur"
            // → 1 av LuckyChanceDenominator chans.
            int luckyNumber = _rng.Next(GameConstants.LuckyChanceDenominator);
            return luckyNumber == GameConstants.LuckyChanceDenominator - 1;
        }
        
        /// <summary>
        /// Avgör hur många (uppsamlingsbara) energi-klot som kastas ut när hjälten tar skada.
        ///
        /// Antalet slumpas i intervallet [skada/2, skada) och kapas sedan av hjältens
        /// kvarvarande hälsa. Två egenskaper följer av detta:
        ///
        ///  • Antalet är ALLTID mindre än skadan som togs (när skada &gt; 0). Även om spelaren
        ///    plockar upp varenda utkastad energi nettoförlorar spelaren minst 1 hälsa — en träff
        ///    kan aldrig bli "gratis".
        ///  • Nära döden (lågt healthRemaining) kapas kaskaden ned mot noll: lite hälsa kvar
        ///    innebär lite energi att spilla.
        /// </summary>
        /// <param name="damageGiven">Faktiskt utdelad skada denna träff (ej fiendens rå-DamageGiven).</param>
        /// <param name="healthRemaining">Hjältens hälsa efter att skadan dragits av.</param>
        private int RemainingEnergyToSpawn(int damageGiven, int healthRemaining)
        {
            int n = damageGiven;
            int health = Math.Max(0, healthRemaining);
            int min = n / 2 >= health ? health : n / 2;
            int max = n >= health ? health : n;
            int count = min >= max ? min : _rng.Next(min, max);
            return count;
        }

        private void MakeItRainEnergi(GameContext context)
        {
            const int whenCollectable = 35; // ~0.6 sekunder skydd (normaliserat till 60 fps-ekvivalenta frames)
            float sx = _energiRain.StartPosX, sy = _energiRain.StartPosY;

            int toSpawn = Math.Min(SpillPerFrame, _energiRain.RemainingToSpawn);
            for (int i = 0; i < toSpawn; i++)
                context.ActiveObjects.Add(new DynamicItem(sx, sy, _services.Assets.GetItem(ItemRef.Energi)!, whenCollectable));

            _energiRain.RemainingToSpawn -= toSpawn;
            if (_energiRain.RemainingToSpawn == 0)
                _energiRain.MakeItRain = false;
        }
    }
}
