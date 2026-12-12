using System;

namespace TheBond.Bond
{
    public enum BondTier { Low, Mid, High }

    public sealed class BondState
    {
        public const int StartingValue = 50;
        public int Value { get; private set; } = StartingValue;
        public BondTier Tier => Value < 35 ? BondTier.Low : Value < 65 ? BondTier.Mid : BondTier.High;
        public event Action<int> Changed;

        public void Reset() => SetValue(StartingValue);

        public void Modify(int delta)
        {
            long nextValue = (long)Value + delta;
            SetValue((int)Math.Max(0, Math.Min(100, nextValue)));
        }

        private void SetValue(int value)
        {
            if (Value == value)
                return;

            Value = value;
            Changed?.Invoke(Value);
        }
    }
}
