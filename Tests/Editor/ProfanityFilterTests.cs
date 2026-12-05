using NUnit.Framework;

namespace SyncVerse.Chat.Tests {
    public class ProfanityFilterTests {
        ProfanityFilter filter;

        [SetUp]
        public void SetUp () {
            filter = new ProfanityFilter ();
        }

        [TestCase ("fuck this")]
        [TestCase ("FUCK")]
        [TestCase ("motherfucker")]
        [TestCase ("fuuuuck")]
        [TestCase ("f u c k off")]
        [TestCase ("f.u.c.k")]
        [TestCase ("sh!t")]
        [TestCase ("a55hole")]
        [TestCase ("you are an ass!")]
        [TestCase ("asssss")]
        [TestCase ("b1tch")]
        [TestCase ("ƒuck")]
        [TestCase ("fｕck")]
        [TestCase ("fu​ck")]
        [TestCase ("dіck")] // Cyrillic і
        [TestCase ("kill your self")]
        [TestCase ("kys")]
        [TestCase ("you idiot")]
        [TestCase ("this game sucks")]
        public void CatchesEnglish (string text) {
            Assert.IsTrue (filter.Contains (text), text);
        }

        [TestCase ("يا شرموط")]
        [TestCase ("كس امك")]
        [TestCase ("كسمك")]
        [TestCase ("يا حمار")]
        [TestCase ("يلعن ابوك")]
        [TestCase ("شَرْمُوط")] // tashkeel
        [TestCase ("شرـــموط")] // tatweel
        [TestCase ("أنت غبي")]
        public void CatchesArabic (string text) {
            Assert.IsTrue (filter.Contains (text), text);
        }

        [TestCase ("ya 7mar")]
        [TestCase ("kos omak")]
        [TestCase ("sharmota")]
        [TestCase ("yel3an")]
        [TestCase ("ya kalb")]
        public void CatchesArabizi (string text) {
            Assert.IsTrue (filter.Contains (text), text);
        }

        [TestCase ("hello there")]
        [TestCase ("I passed the class assignment")]
        [TestCase ("as soon as possible")]
        [TestCase ("grape juice")]
        [TestCase ("Scunthorpe United")]
        [TestCase ("my therapist says hi")]
        [TestCase ("cocktail party")]
        [TestCase ("shiitake mushrooms")]
        [TestCase ("Dickens wrote books")]
        [TestCase ("assassin creed")]
        [TestCase ("mass effect")]
        [TestCase ("نيكول كيدمان")]
        [TestCase ("مرحبا كيف حالك")]
        [TestCase ("gg wp 2024")]
        [TestCase ("hit the ball")]
        [TestCase ("good game!!!")]
        [TestCase ("")]
        public void LeavesCleanTextAlone (string text) {
            Assert.IsFalse (filter.Contains (text), text);
        }

        [Test]
        public void MasksOnlyTheOffendingWord () {
            var masked = filter.MaskText ("well shit happens", out bool changed);
            Assert.IsTrue (changed);
            Assert.AreEqual ("well **** happens", masked);
        }

        [Test]
        public void MasksEveryLetterOfASpacedOutWord () {
            Assert.AreEqual ("* * * * off", filter.MaskText ("f u c k off", out _));
        }

        [Test]
        public void MildInsultsCanBeTurnedOff () {
            var lenient = new ProfanityFilter (includeMildInsults: false);
            Assert.IsFalse (lenient.Contains ("you idiot"));
            Assert.IsFalse (lenient.Contains ("يا حمار"));
            Assert.IsTrue (lenient.Contains ("fuck"));
        }

        [Test]
        public void CustomWordsAndAllowList () {
            filter.AddWords ("noob");
            Assert.IsTrue (filter.Contains ("you n00b"));
            Assert.IsFalse (filter.Contains ("noobish"), "whole-word entries do not match inside words");
            filter.AddAnywhere ("griefer");
            Assert.IsTrue (filter.Contains ("supergriefers"));
            filter.AddAllowed ("supergriefers");
            Assert.IsFalse (filter.Contains ("supergriefers"));
        }

        [Test]
        public void ModesFollowDirection () {
            filter.Outgoing = ProfanityFilter.Mode.Block;
            var outgoing = filter.Filter ("shit", new ChatFilterContext (ChatDirection.Outgoing, ChatKind.Room, 1, null));
            Assert.AreEqual (ChatFilterAction.Block, outgoing.Action);
            Assert.AreEqual (ProfanityFilter.DefaultBlockMessage, outgoing.Reason);
            var incoming = filter.Filter ("shit", new ChatFilterContext (ChatDirection.Incoming, ChatKind.Room, 1, null));
            Assert.AreEqual (ChatFilterAction.Mask, incoming.Action);
            Assert.AreEqual ("****", incoming.Text);
            var clean = filter.Filter ("hello", new ChatFilterContext (ChatDirection.Incoming, ChatKind.Room, 1, null));
            Assert.AreEqual (ChatFilterAction.Allow, clean.Action);
            Assert.AreEqual ("hello", clean.Text);
        }

        [TestCase ("Bass Player", false)]
        [TestCase ("Nicole", false)]
        [TestCase ("Sara_99", false)]
        [TestCase ("You Suck It", true)]
        [TestCase ("xXfuckXx", true)]
        [TestCase ("Big Idiot", true)]
        public void Names (string name, bool blocked) {
            Assert.AreEqual (blocked, filter.IsBlockedName (name), name);
        }
    }
}
