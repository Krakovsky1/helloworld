using System.Collections.Generic;

// FR-35: VIP priania sa plnia po jednom, v danom poradí.
// Splniť sa dá len prvé nedokončené. Pokus o neskoršie prianie vráti WishLocked a nič nezmení.
public enum VipWishState
{
    Missing,
    InProgress,
    Done
}

public enum VipWishResult
{
    Started,
    Finished,
    WishLocked,
    NoneLeft
}

public sealed class VipWishList
{
    public const int Count = 3;

    static readonly string[] Slovak =
    {
        "Pripraviť izbu",
        "Pripraviť drink",
        "Pripraviť jedlo",
        "Pripraviť lehátko",
        "Pripraviť výhľad"
    };

    static readonly string[] English =
    {
        "Prepare the room",
        "Prepare a drink",
        "Prepare the meal",
        "Prepare a lounger",
        "Prepare the view"
    };

    public readonly int[] Kinds;
    public readonly VipWishState[] States;

    VipWishList(int[] kinds)
    {
        Kinds = kinds;
        States = new VipWishState[kinds.Length];
    }

    public static VipWishList Create(string vipId)
    {
        int span = Slovak.Length;
        int hash = StableHash(vipId);
        var kinds = new int[Count];
        var used = new bool[span];
        for (int i = 0; i < Count; i++)
        {
            int pick = Positive(hash + i * 17) % span;
            int guard = 0;
            while (used[pick] && guard < span)
            {
                pick = (pick + 1) % span;
                guard++;
            }

            used[pick] = true;
            kinds[i] = pick;
        }

        return new VipWishList(kinds);
    }

    public static VipWishList Restore(IList<int> kinds, IList<int> states)
    {
        if (kinds == null || kinds.Count != Count)
            return null;

        var list = new VipWishList(new[] { kinds[0], kinds[1], kinds[2] });
        for (int i = 0; i < Count; i++)
        {
            int state = states != null && i < states.Count ? states[i] : 0;
            if (state < 0 || state > (int)VipWishState.Done)
                state = 0;
            list.States[i] = (VipWishState)state;
        }

        return list;
    }

    public bool AllDone
    {
        get
        {
            for (int i = 0; i < States.Length; i++)
                if (States[i] != VipWishState.Done)
                    return false;
            return true;
        }
    }

    public int FirstOpen
    {
        get
        {
            for (int i = 0; i < States.Length; i++)
                if (States[i] != VipWishState.Done)
                    return i;
            return -1;
        }
    }

    // Prijme len prvé nedokončené prianie. Iný index stav nezmení.
    public VipWishResult TryComplete(int index)
    {
        int first = FirstOpen;
        if (first < 0)
            return VipWishResult.NoneLeft;
        if (index != first)
            return VipWishResult.WishLocked;

        if (States[index] == VipWishState.Missing)
        {
            States[index] = VipWishState.InProgress;
            return VipWishResult.Started;
        }

        if (States[index] == VipWishState.InProgress)
        {
            States[index] = VipWishState.Done;
            return VipWishResult.Finished;
        }

        return VipWishResult.WishLocked;
    }

    public VipWishResult CompleteNext()
    {
        int first = FirstOpen;
        if (first < 0)
            return VipWishResult.NoneLeft;
        return TryComplete(first);
    }

    public string Label(int index, bool english)
    {
        int kind = Kinds[index];
        if (kind < 0 || kind >= Slovak.Length)
            kind = 0;
        return english ? English[kind] : Slovak[kind];
    }

    static int StableHash(string value)
    {
        if (string.IsNullOrEmpty(value))
            return 1;
        int hash = 17;
        for (int i = 0; i < value.Length; i++)
            hash = hash * 31 + value[i];
        return hash;
    }

    static int Positive(int value)
    {
        if (value == int.MinValue)
            return 0;
        return value < 0 ? -value : value;
    }
}
