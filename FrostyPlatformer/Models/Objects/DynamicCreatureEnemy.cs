#nullable enable
using FrostyPlatformer.Global;
using FrostyPlatformer.Models;
using FrostyPlatformer.Rendering;
using System;

namespace FrostyPlatformer.Models.Objects
{

    public class DynamicCreatureEnemyPenguin : Creature
    {

        public DynamicCreatureEnemyPenguin() : base("enemyone", SpriteId.EnemyPenguin)
        {
            Friendly = false;
            Health = 2;
            MaxHealth = 2;
            SolidVsDynamic = true;
            SolidVsMap = true;
            DamageGiven = 4;
        }

        public override void Behaviour(float fElapsedTime, DynamicGameObject? player = null)
        {
            if (Health <= 0)
            {
                vx = 0;
                vy = 0;
                SolidVsDynamic = false;
                IsAttackable = false;
                return;
            }

            if (player != null)
            {
                // För att jaga player. 

                // no default behaviour
                // Check if player is nearby
                float fTargetX = player.px - px;
                float fTargetY = player.py - py;
                float fDistance = (float)Math.Sqrt(fTargetX * fTargetX + fTargetY * fTargetY);

                StateTick -= fElapsedTime;

                if (StateTick <= 0.0f) // för att inte göra beslut så ofta. 
                {
                    if (fDistance < 6.0f)
                    {
                        Ticker = 0;

                        vx = (fTargetX / fDistance) * 2.0f;
                    }
                    else
                    {
                        vx = 0;
                        vy = 0;
                        Ticker++;
                    }

                    StateTick += 1.0f;


                    // enkel hantera om idle
                    if (Ticker > 7)
                    {
                        var vändåt = GetFacingDirection();

                        if (vändåt == 1)
                        {
                            //vänster Enum.Direction.WEST
                            vx = 0.12f;
                        }
                        else if (vändåt == 3)
                        {
                            // höger Enum.Direction.EAST
                            vx = -0.12f;
                        }

                        Ticker = 0;
                    }

                }
            }

        }
    }


    public class DynamicCreatureEnemyWalrus : Creature
    {

        /// <summary>Patrullerar, och vänder därför när en annan fiende står i vägen.</summary>
        public override bool TurnsBackFromEnemies => true;

        public DynamicCreatureEnemyWalrus() : base("enemytwo", SpriteId.EnemyWalrus)
        {
            Friendly = false;
            Health = 2;
            MaxHealth = 2;
            SolidVsDynamic = true;
            SolidVsMap = true;
            DamageGiven = 2;
        }

        public override void Behaviour(float fElapsedTime, DynamicGameObject? player = null)
        {
            if (Health <= 0)
            {
                vx = 0;
                vy = 0;
                SolidVsDynamic = false;
                IsAttackable = false;
                Patrol = Enum.Actions.Left;
                return;
            }

            if (player != null)
            {
                // patrol (and fear of heights)

                StateTick -= fElapsedTime;

                if (StateTick <= 0.0f) // för att inte göra beslut så ofta. 
                {
                    if (Patrol == Enum.Actions.Left)
                    {
                        vx = -2;
                    }
                    else if (Patrol == Enum.Actions.Right)
                    {
                        vx = 2;
                    }
                    else
                    {
                        vy = 0;
                        vx = 0;

                    }

                    StateTick += 1.0f;
                }
            }

        }

        public override void OnWallCollision(ref float newX, bool turnPatrol, bool movingLeft, IMapData map, float fBorder)
        {
            if (movingLeft)
            {
                bool solid1 = map.GetSolid((int)(newX + 0f), (int)(py + 0f) + 1);
                bool solid2 = map.GetSolid((int)(newX + 0f), (int)(py + 0.9f) + 1);
                if (!solid1 || !solid2 || turnPatrol) { newX += 0.1f; vx = 2; Patrol = Enum.Actions.Right; }
                else Patrol = Enum.Actions.Left;
            }
            else
            {
                float inset = GameConstants.HitboxInset;
                bool solid1 = map.GetSolid((int)(newX + (1f - fBorder)), (int)(py + fBorder) + 1);
                bool solid2 = map.GetSolid((int)(newX + (1f - fBorder)), (int)(py + inset) + 1);
                if (!solid1 || !solid2 || turnPatrol) { newX = (int)newX; vx = -2; Patrol = Enum.Actions.Left; }
                else Patrol = Enum.Actions.Right;
            }
        }
    }

    public class DynamicCreatureEnemyFrost : Creature
    {
        // Frostens räknare är gjorda för 60 bilder per sekund. De räknar därför 60-delar av en sekund, inte bilder.
        private const float StepsPerSecond = 60f;
        // Så nära 60 bilder per sekund räknas varje bild som exakt ett steg, annars ger små ojämnheter 0 eller 2 ibland.
        private const float OneStepTolerance = 0.15f;

        private int   _steps = 1;      // steg att räkna den här bilden, från förra bildens tid
        private float _stepRemainder;  // tid som inte räknats än, i steg

        /// <summary>Bestämmer själv vid väggen: vänder, eller trycker på medan den hoppar.</summary>
        public override bool StopsAtWalls => false;

        /// <summary>Patrullerar, och vänder därför när en annan fiende står i vägen.</summary>
        public override bool TurnsBackFromEnemies => true;

        public DynamicCreatureEnemyFrost() : base("enemythree", SpriteId.EnemyFrost)
        {
            Friendly = false;
            Health = 2;
            MaxHealth = 2;
            SolidVsDynamic = true;
            SolidVsMap = true;
            DamageGiven = 6;



        }

        // Körs sist varje bild, även när frosten knuffas. OnWallCollision och OnStuckCheck använder stegen nästa bild.
        public override void Update(float elapsedTime, DynamicGameObject? player = null)
        {
            CountSteps(elapsedTime);
            base.Update(elapsedTime, player);
        }

        private void CountSteps(float elapsedTime)
        {
            float steps = elapsedTime * StepsPerSecond;
            if (Math.Abs(steps - 1f) <= OneStepTolerance) { _steps = 1; return; }

            _stepRemainder += steps;
            _steps = (int)MathF.Round(_stepRemainder);
            _stepRemainder -= _steps;
        }

        public override void Behaviour(float fElapsedTime, DynamicGameObject? player = null)
        {
            if (Health <= 0)
            {
                vx = 0;
                vy = 0;
                SolidVsDynamic = false;
                IsAttackable = false;
                Patrol = Enum.Actions.Left;
                return;
            }

            if (player != null)
            {
                // patrol (and fear of heights)

                StateTick -= fElapsedTime;

                if (StateTick <= 0.0f) // för att inte göra beslut så ofta. 
                {
                    if (Patrol == Enum.Actions.Left)
                    {
                        vx = -1;
                    }
                    else if (Patrol == Enum.Actions.Right)
                    {
                        vx = 1;
                    }
                    else
                    {
                        vy = 0;
                        vx = 0;

                    }


                    StateTick += 1.0f;
                }
            }

        }

        public override void OnWallCollision(ref float newX, bool turnPatrol, bool movingLeft, IMapData map, float fBorder)
        {
            Ticker += _steps;

            if (DoSpecialAction)
            {
                bool solid = map.GetSolid((int)(px + 0f), (int)(py + 0f) + 1);
                if (solid && !HasJumped) { vy = GameConstants.EnemyJumpVelocity; HasJumped = true; }
                else if (solid && HasJumped)
                {
                    if (DoneSpecialAction == 1) { Ticker = 0; DoSpecialAction = false; DoneSpecialAction = 0; HasJumped = false; }
                    else DoneSpecialAction = 1;
                }
            }
            if (!DoSpecialAction)
            {
                if (movingLeft)
                {
                    if (turnPatrol) { newX += 0.1f; vx = 1; Patrol = Enum.Actions.Right; }
                    else { Patrol = Enum.Actions.Left; if (Ticker > 8) DoSpecialAction = true; }
                }
                else
                {
                    if (turnPatrol) { newX = (int)newX; vx = -1; Patrol = Enum.Actions.Left; }
                    else { Patrol = Enum.Actions.Right; if (Ticker > 8) DoSpecialAction = true; }
                }
            }
            if (movingLeft)
            {
                if ((int)(newX + 1f) <= FromCor) { newX += 0.1f; vx = 1; Patrol = Enum.Actions.Right; }
            }
            else
            {
                if ((int)newX >= ToCor) { newX = (int)newX; vx = -1; Patrol = Enum.Actions.Left; }
            }
        }

        public override void OnStuckCheck()
        {
            for (int i = 0; i < _steps; i++) StuckCheckStep();
        }

        private void StuckCheckStep()
        {
            if (PrevTick == 10)      SampleOne   = px;
            else if (PrevTick == 30) SampleTow   = px;
            else if (PrevTick == 50) SampleThree = px;

            if (PrevTick >= 50)
            {
                float c1 = Math.Abs(SampleOne - SampleTow);
                if (c1 <= 0.3f)
                {
                    float c2 = Math.Abs(SampleOne - SampleThree);
                    if (c2 <= 0.3f)
                    {
                        float curr = px;
                        if (Math.Abs(curr - SampleOne) < 5 && Math.Abs(curr - SampleTow) < 5 && Math.Abs(curr - SampleThree) < 5)
                            vy = -2;
                    }
                }
            }
            if (PrevTick >= 60) PrevTick = 0;
            PrevTick++;
        }
    }


    public class DynamicCreatureEnemyWind : Creature
    {

        public DynamicCreatureEnemyWind() : base("enemywind", SpriteId.EnemyWind)
        {
            Friendly = true;
            Health = 50;
            MaxHealth = 50;
            SolidVsDynamic = true;
            SolidVsMap = true;
            DamageGiven = 0;
        }

        public override void Behaviour(float fElapsedTime, DynamicGameObject? player = null)
        {
            if (Health <= 0)
            {
                vx = 0;
                vy = 0;
                SolidVsDynamic = false;
                IsAttackable = false;
                return;
            }

            if (player != null)
            {
                // patrol (and fear of heights)

                StateTick -= fElapsedTime;

                if (StateTick <= 0.0f) // för att inte göra beslut så ofta. 
                {
                    if (Patrol == Enum.Actions.Left)
                    {
                        vx = -2;
                    }
                    else if (Patrol == Enum.Actions.Right)
                    {
                        vx = 2;
                    }
                    else
                    {
                        vx = 0;
                        vy = 0;
                    }

                    StateTick += 1.0f;
                }
            }

        }
    }

}
