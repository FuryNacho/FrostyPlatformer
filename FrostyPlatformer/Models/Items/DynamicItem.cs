using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Global;
using FrostyPlatformer.Rendering;
using System;

namespace FrostyPlatformer.Models.Items
{
    public class DynamicItem : DynamicGameObject
    {


        /// <param name="random">Slumpen för kastet när energin sprutar ut. Delas med portalerna och snön.</param>
        public DynamicItem(float x, float y, Item item, Random random, int Collectable = 0, int id = 0)
        : base("pickup")
        {
            px = x;
            py = y;
            SolidVsDynamic = false;
            SolidVsMap = false;
            Friendly = true;
            Collected = false;
            this.item = item;
            _random = random;
            this.Collectable = Collectable;
            
            if (Collectable > 0)
            {
                IsTempEnergi = true;
            }
            CoinId = id;
        }



        public Item item { get; set; }
        public bool Collected { get; set; }
        /// <summary>
        /// Räknar ned i 60fps-ekvivalenta frames. Positivt värde = ännu inte plockbar.
        /// </summary>
        public int Collectable { get; set; }

        private readonly Random _random;

        // Normaliserar tidsmätning mot 60 fps så skyddsperioden stämmer oavsett verklig FPS.
        private bool  _launched = false;
        private float _subTick  = 0f;
      

        public override void DrawSelf(IRenderContext graphics, float ox, float oy)
        {
            if (Collected) return;

            int spriteX = 0;
            int spriteY = 0;
            if (this.IsTempEnergi)
            {
                // Animera in
                if (Collectable > 12)
                    spriteX = 16 * 4;
                else if (Collectable > 8)
                    spriteX = 16 * 3;
                else if (Collectable > 4)
                    spriteX = 16 * 2;
                else if (Collectable > 0)
                    spriteX = 16 * 1;
                // Animera ut
                else if (Collectable > -48)
                    spriteX = 16 * 1;
                else if (Collectable > -52)
                    spriteX = 16 * 2;
                else if (Collectable > -56)
                    spriteX = 16 * 3;
                else if (Collectable > -60)
                    spriteX = 16 * 4;
            }

            int screenX = ToPixel(px, ox);
            int screenY = ToPixel(py, oy);
            // Alla spelplockobjekt ritar från SpriteId.Items-arket (ItemEnergi -> "items")
            graphics.DrawPartialSprite(SpriteId.Items, screenX, screenY, spriteX, spriteY, 16, 16);
        }

        public override void Update(float elapsedTime, DynamicGameObject? player = null)
        {
            if (!IsTempEnergi) return;

            // Sätt kasthastighet en gång direkt när objektet aktiveras.
            if (!_launched)
            {
                _launched = true;
                vx = _random.Next(-5, 5);
                vy = _random.Next(-14, -3);
            }

            // Räkna ned Collectable i 60 fps-ekvivalenta steg så att skyddsperioden
            // (Collectable > 0) och bort-animationen (Collectable < -64) tar lika lång
            // tid oavsett om spelet körs med 60 fps eller 240 fps.
            _subTick += elapsedTime * 60f;
            while (_subTick >= 1f)
            {
                Collectable--;
                _subTick -= 1f;
                if (Collectable < -64) { RemoveCount = 5; break; }
            }
        }

        public override void OnInteract(DynamicGameObject? player = null)
        {
            if (Collected || Collectable > 0)
                return;



            item.OnInteract(player!);

            Collected = true;
            RemoveCount = GameConstants.ObjectCleanupCount;   // borta före nästa logiksteg, som kan komma innan något ritas
        }
    }
}
