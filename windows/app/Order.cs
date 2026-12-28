// Favorites, what was opened when, and the ways to sort the lists.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GhostLibrary
{
    public class Use { public DateTime Last { get; set; } public int Times { get; set; } }

    /// <summary>What the user did with each tile. The key is its kind and name, so a ghost keeps its star when it's installed or its file moves.</summary>
    public class Marks
    {
        public List<string> Favorites { get; set; }
        public Dictionary<string, Use> Used { get; set; }
        public Marks() { Favorites = new List<string>(); Used = new Dictionary<string, Use>(); }
        public bool Loved(string key) { return Favorites.Contains(key); }
        public void Love(string key, bool on) { Favorites.Remove(key); if (on) Favorites.Add(key); }
        public Use Of(string key) { Use u; return Used.TryGetValue(key, out u) ? u : new Use(); }
        public void Opened(string key) { Used[key] = new Use { Last = DateTime.UtcNow, Times = Of(key).Times + 1 }; }
    }

    /// <summary>One way to sort. Tiles without a value come last in both directions.</summary>
    class Order
    {
        public string Id, Name, First, Last, Kinds;     // First: what the button says in the usual direction. Kinds: the tabs that have it
        public bool Down;                               // the usual direction starts at the largest
        public Func<Card, IComparable> Value;           // null: not known
        public Func<Card, string> Show;                 // what the tile says under the name, or null for the usual line

        static IComparable Some(DateTime d) { return Known(d) ? (IComparable)d.ToUniversalTime() : null; }
        static IComparable Some(long n) { return n > 0 ? (IComparable)n : null; }
        static bool Known(DateTime d) { return d.Year > 1997; }
        static string Day(DateTime d, string otherwise) { return Known(d) ? d.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture) : otherwise; }
        public static string Weight(long n)
        {
            return n >= 1 << 20 ? (n / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB" : Math.Max(1, (n + 512) / 1024) + " KB";
        }

        public static readonly Order[] All =
        {
            new Order { Id = "name", Name = "name", First = "A to Z", Last = "Z to A", Kinds = "ghost balloon shell", Value = c => c.Order },
            new Order { Id = "author", Name = "author", First = "A to Z", Last = "Z to A", Kinds = "ghost balloon shell", Value = c => c.Author == "" ? null : Text.Fold(c.Author), Show = c => c.Author == "" ? "Author not known" : c.Author },
            new Order { Id = "made", Name = "date published", First = "Newest first", Last = "Oldest first", Down = true, Kinds = "ghost balloon shell", Value = c => Some(c.Released.Day), Show = c => Day(c.Released.Day, "Date not known") },
            new Order { Id = "added", Name = "date added", First = "Newest first", Last = "Oldest first", Down = true, Kinds = "ghost balloon shell", Value = c => Some(c.Added), Show = c => Day(c.Added, "Date not known") },
            new Order { Id = "used", Name = "last used", First = "Newest first", Last = "Oldest first", Down = true, Kinds = "ghost balloon shell", Value = c => Some(c.Used), Show = c => Day(c.Used, "Not used yet") },
            new Order { Id = "times", Name = "times opened", First = "Most first", Last = "Fewest first", Down = true, Kinds = "ghost balloon shell", Value = c => Some(c.Times), Show = c => c.Times == 0 ? "Not opened here yet" : "Opened " + Text.Count(c.Times, "time") },
            new Order { Id = "size", Name = "size", First = "Largest first", Last = "Smallest first", Down = true, Kinds = "ghost balloon shell", Value = c => Some(c.Size), Show = c => c.Size == 0 ? "Size not known" : Weight(c.Size) },
            new Order { Id = "outfits", Name = "outfits", First = "Most first", Last = "Fewest first", Down = true, Kinds = "ghost", Value = c => Some(c.Outfits), Show = c => c.Outfits == 0 ? "No other outfits" : Text.Count(c.Outfits, "outfit") },
            new Order { Id = "poses", Name = "poses", First = "Most first", Last = "Fewest first", Down = true, Kinds = "ghost shell", Value = c => Some(c.Poses), Show = c => c.Poses == 0 ? "No poses found" : Text.Count(c.Poses, "pose") },
            new Order { Id = "script", Name = "amount of dialogue", First = "Most first", Last = "Least first", Down = true, Kinds = "ghost", Value = c => Some(c.Script), Show = c => c.Script == 0 ? "No dialogue found" : Weight(c.Script) + " of dialogue" },
            new Order { Id = "loved", Name = "favorites", First = "Favorites first", Last = "Favorites last", Down = true, Kinds = "ghost balloon shell", Value = c => c.Loved ? 1 : 0 },
        };
        public static List<Order> For(string kind) { return All.Where(o => o.Kinds.Split(' ').Contains(kind)).ToList(); }
        public static Order Find(string id, string kind) { return For(kind).FirstOrDefault(o => o.Id == id) ?? All[0]; }

        public List<Card> Sort(IEnumerable<Card> cards, bool back)
        {
            var all = cards.Select(c => new { Card = c, Value = Value(c) }).ToList();
            var known = all.Where(x => x.Value != null);
            var one = Down != back ? known.OrderByDescending(x => x.Value) : known.OrderBy(x => x.Value);
            return one.ThenBy(x => x.Card.Order, StringComparer.CurrentCulture).Concat(all.Where(x => x.Value == null).OrderBy(x => x.Card.Order, StringComparer.CurrentCulture)).Select(x => x.Card).ToList();
        }

        /// <summary>The lines about one version in the details.</summary>
        public static string Facts(Card c, Item i)
        {
            var all = new List<string> { "Published: " + Day(c.Released.Day, "not known") + (c.Released.Why != "" ? "\n   " + c.Released.Why : ""),
                "This copy's newest file: " + Day(i.Date, "not known"), "Added to this computer: " + Day(i.Added, "not known"),
                "Last used: " + Day(c.Used, "not yet") + (c.Times > 0 ? ", opened from here " + Text.Count(c.Times, "time") : ""), "Size: " + (i.Size == 0 ? "not known" : Weight(i.Size) + " unpacked") };
            if (i.Kind != "balloon") all.Add("Poses: " + i.Poses);
            if (i.Kind == "ghost") all.Add("Dialogue: " + (i.Script == 0 ? "none found" : Weight(i.Script)));
            return string.Join("\n", all);
        }
    }
}
