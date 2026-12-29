namespace Erp.Seeder.Simulation;

/// <summary>
/// True for every <paramref name="nth"/> occasion, starting at a random one. Unlike a dice roll it makes sure that even
/// a small year has each kind of correction. <see cref="Postpone"/> keeps a chance that could not be used.
/// </summary>
internal sealed class Every(int nth, int firstAt)
{
    private int _count;
    private bool _postponed;

    public bool Next()
    {
        var due = _count++ % nth == firstAt % nth || _postponed;
        _postponed = false;
        return due;
    }

    public void Postpone() => _postponed = true;
}
