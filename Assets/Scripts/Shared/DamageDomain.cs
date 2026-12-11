namespace TheBond.Shared
{
    /// <summary>
    /// Which world an actor or attack belongs to. Damage is only accepted when the
    /// attack's domain matches the target's domain.
    /// Player and physical enemies are Physical; the partner and digital enemies are Digital.
    /// </summary>
    public enum DamageDomain
    {
        Physical,
        Digital
    }
}
