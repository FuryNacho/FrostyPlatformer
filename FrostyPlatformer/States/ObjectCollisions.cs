#nullable enable
using FrostyPlatformer.Core;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Vad som händer när två objekt på en bana möts: knuff, skada, stamp eller upplockning.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Utbruten medhjälpare till GameplayState (SRP)
    ///
    /// MOTIVERING:
    /// Reglerna för krockar mellan objekt är många, men de behöver inte hoppminnet i
    /// GameplayState. Krockar mot kartans väggar räknas ut av CollisionSystem.
    ///
    /// ANVÄNDNING:
    /// Skapas av GameplayState, som anropar den för varje par av objekt i UpdateObject.
    /// Skadan sköts av HeroDamage och stampar på bossens delar av BossFight.
    /// </remarks>
    internal sealed class ObjectCollisions
    {
        private readonly GameServices _services;
        private readonly HeroDamage _heroDamage;
        private readonly BossFight _boss;

        public ObjectCollisions(GameServices services, HeroDamage heroDamage, BossFight boss)
        {
            _services = services;
            _heroDamage = heroDamage;
            _boss = boss;
        }

        /// <summary>Krock mellan två solida objekt. Flyttar <paramref name="dx"/>/<paramref name="dy"/> intill det andra.</summary>
        /// <returns>Sant om hjälten stampade på något och får chans till ett extra hopp.</returns>
        public bool HandleDynamicCollision(DynamicGameObject obj, DynamicGameObject other,
            GameContext context, ref float dx, ref float dy)
        {
            // Istapp mot jättens näve → krossas PÅ PLATS (som mot marken) i stället för att fastna/blockeras
            // på den (båda är icke-vänliga → vanlig kollision skulle bara knuffa). Hoppar över positions-
            // resolutionen så skärvorna lossnar där de möttes.
            if ((obj is DynamicCreatureBossIcicle || other is DynamicCreatureBossIcicle) &&
                (obj is DynamicCreatureGiantArm    || other is DynamicCreatureGiantArm) &&
                CollisionSystem.Overlaps(dx, dy, other))
            {
                var ic = (obj as DynamicCreatureBossIcicle) ?? (DynamicCreatureBossIcicle)other;
                ic.Shatter();
                return false;
            }

            // Horisontell krock
            if (CollisionSystem.Overlaps(dx, obj.py, other))
            {
                if (obj.vx < 0)
                {
                    dx = other.px + 1f;
                    if (other.Friendly != obj.Friendly)
                    {
                        if (other.IsHero) _heroDamage.DamageHero((Creature)obj, (Creature)other);
                        else _heroDamage.DamageHero((Creature)other, (Creature)obj);
                    }
                }
                else
                {
                    dx = other.px - 1f;
                    if (other.Friendly != obj.Friendly)
                    {
                        if (other.IsHero) _heroDamage.DamageHero((Creature)obj, (Creature)other);
                        else _heroDamage.DamageHero((Creature)other, (Creature)obj);
                    }
                }

                if (obj.TurnsBackFromEnemies && !other.Friendly)
                {
                    if (obj.Patrol == Enum.Actions.Right) { obj.Patrol = Enum.Actions.Left; obj.vx = -2; }
                    else { obj.Patrol = Enum.Actions.Right; obj.vx = 2; }
                }
            }

            // Vertikal krock
            if (CollisionSystem.Overlaps(dx, dy, other))
            {
                if (obj.vy < 0)
                {
                    dy = other.py + 1f;
                    if (other.Friendly != obj.Friendly)
                    {
                        if (!other.Friendly)
                        { if (context.Player!.px > other.px) _heroDamage.DamageHero((Creature)obj, (Creature)other); }
                        else
                        { if (!obj.IsHero) { context.Player!.vy = -5.5f; context.Player.Grounded = true; return JumpDamage((Creature)context.Player, (Creature)obj, context); } }
                    }
                }
                else
                {
                    dy = other.py - 1f;
                    if (other.Friendly != obj.Friendly)
                    {
                        if (!other.Friendly)
                        {
                            if (other.HurtsFromAbove)
                                _heroDamage.DamageHero((Creature)other, (Creature)context.Player!);
                            else
                            { context.Player!.vy = -5.5f; context.Player.Grounded = true; return JumpDamage((Creature)context.Player, (Creature)other, context); }
                        }
                        else
                            _heroDamage.DamageHero((Creature)obj, (Creature)context.Player!);
                    }
                    // Akt 2: en svärm-kopia som landar ovanpå en annan hoppar sidledes av (sprider
                    // ut klungan i stället för att torna). Den ÖVRE kopian (obj) får impulsen.
                    else if (obj is DynamicCreatureSwarmCopy topCopy && other is DynamicCreatureSwarmCopy)
                        topCopy.OnStackedOn(other.px);
                }
            }

            return false;
        }

        /// <summary>Hjälten möter något som inte är solidt, till exempel energi eller en portal.</summary>
        public void HandleHeroPickup(DynamicGameObject hero, DynamicGameObject other,
            GameContext context, float dx)
        {
            // Varelser är inga upplockningar, inte ens när de för stunden inte är solida. Utan det här
            // hördes upplockningsljudet av istappar, jätten och undanknuffade fiender.
            if (other is Creature) return;

            // Döden upptäcks först nästa logiksteg. Utan det här kunde energi väcka en död hjälte till liv.
            if (other is DynamicItem && hero is Creature { Health: < 1 }) return;

            if (CollisionSystem.Overlaps(dx, hero.py, other))
            {
                if (hero.IsAttackable)
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.PickUp);

                if (other.CoinId > 0)
                    context.CollectedEnergiIds.Add(other.CoinId);

                context.CurrentLevel!.OnInteraction(context.ActiveObjects, other, Enum.NATURE.WALK);
                other.OnInteract(hero);
            }
        }

        // Sant om stampen ger hjälten chans till ett extra hopp.
        private bool JumpDamage(Creature assailant, Creature victim, GameContext context)
        {
            _services.Audio.Play(Global.GlobalNamespace.SoundRef.Damage);

            if (_boss.HandleStomp(assailant, victim, context, out bool opensJumpWindow))
            {
                return opensJumpWindow;
            }

            if (!victim.IsIndestructible)
            {
                victim.Health = 0; victim.Redundant = true; victim.RemoveCount = 1;
                return true;
            }

            return false;
        }
    }
}
