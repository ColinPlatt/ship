using Ship.Domain;

namespace Ship.Simulation
{
    /// <summary>Minimal slice of PLAN.md's EconomyState: authoritative cash on hand. Only the command
    /// pipeline is allowed to mutate this, and always via checked arithmetic.</summary>
    public sealed class EconomyState
    {
        public Money Cash { get; private set; }

        public EconomyState(Money startingCash)
        {
            Cash = startingCash;
        }

        public void Credit(Money amount) => Cash = checked(Cash + amount);

        public void Debit(Money amount) => Cash = checked(Cash - amount);
    }
}
