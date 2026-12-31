namespace Debrief.Core
{
    /// <summary>
    /// What the distance leaves of sounds that do not belong to what the camera shows. In the game's own files the far roar of a jet is as loud as its
    /// close one, so a fighter five kilometres away could drown out the engine of the aircraft in the picture.
    /// </summary>
    public static class Hearing
    {
        /// <summary>Engines of aircraft that the camera does not follow: untouched up to 1.5 km, half at 3 km, an eighth at 5.5 km.</summary>
        public static float Engine(float distance) => Left(distance, 1500f, 1500f);
        /// <summary>Explosions that are not nuclear: untouched up to 3 km, about 40% at 6 km.</summary>
        public static float Blast(float distance) => Left(distance, 3000f, 2500f);
        private static float Left(float distance, float from, float half) { if (!(distance > from)) return 1f; float x = (distance - from) / half; return 1f / (1f + x * x); }
    }
}
