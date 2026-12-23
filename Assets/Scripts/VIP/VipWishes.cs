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
    public readonly int[] Workers;

    VipWishList(int[] kinds)
    {
        Kinds = kinds;
        States = new VipWishState[kinds.Length];
        Workers = new int[kinds.Length];
        for (int i = 0; i < Workers.Length; i++)
            Workers[i] = -1;
    }

    // Izba a výhľad berie hotel, drink bar, jedlo reštauráciu, lehátko bazén alebo wellness.
    public static GuestNeedType Service(int kind)
    {
        switch (kind)
        {
            case 1: return GuestNeedType.Drink;
            case 2: return GuestNeedType.Food;
            case 3: return GuestNeedType.Relax;
            default: return GuestNeedType.Room;
        }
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

    public static VipWishList Restore(IList<int> kinds, IList<int> states, IList<int> workers = null)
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
            int worker = workers != null && i < workers.Count ? workers[i] : -1;
            list.Workers[i] = worker >= 0 ? worker : -1;
        }

        return list;
    }

    // Prvé čakajúce prianie prejde na Prebieha a zapamätá si zamestnanca.
    public bool TryAssign(int index, int employeeId)
    {
        int first = FirstOpen;
        if (first < 0 || index != first || employeeId < 0)
            return false;
        if (States[index] != VipWishState.Missing)
            return false;

        States[index] = VipWishState.InProgress;
        Workers[index] = employeeId;
        return true;
    }

    public void ClearWorker(int index)
    {
        if (index >= 0 && index < Workers.Length)
            Workers[index] = -1;
    }

    // Rozrobené prianie sa vráti na Čaká, keď zamestnanca už niet.
    public void Abandon(int index)
    {
        if (index < 0 || index >= States.Length)
            return;
        if (States[index] != VipWishState.InProgress)
            return;
        States[index] = VipWishState.Missing;
        Workers[index] = -1;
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

    // Dokončí len prianie, ktoré už zamestnanec robí. Samo od seba ho nespustí.
    public VipWishResult TryComplete(int index)
    {
        int first = FirstOpen;
        if (first < 0)
            return VipWishResult.NoneLeft;
        if (index != first)
            return VipWishResult.WishLocked;

        if (States[index] != VipWishState.InProgress || Workers[index] < 0)
            return VipWishResult.WishLocked;

        States[index] = VipWishState.Done;
        return VipWishResult.Finished;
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
