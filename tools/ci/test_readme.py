"""The test build's README names the zip of this version (review 0.11 #12: it still said 0.10.1)."""
import os
import re
import unittest

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


def read(*parts):
    with open(os.path.join(ROOT, *parts), encoding="utf-8-sig") as f:
        return f.read()


class ReadmeTests(unittest.TestCase):
    def test_every_zip_name_is_this_version(self):
        version = re.search(r"<Version>([^<]+)</Version>", read("Directory.Build.props")).group(1)
        names = re.findall(r"Sahar-([0-9.]+)-test-win-x64\.zip", read("packaging", "README-test-build.txt"))
        self.assertTrue(names)
        self.assertEqual({version}, set(names))

    def test_every_setup_name_is_this_version(self):
        version = re.search(r"<Version>([^<]+)</Version>", read("Directory.Build.props")).group(1)
        for doc in (("packaging", "README-test-build.txt"), ("README.md",)):
            names = re.findall(r"Sahar-Setup-([0-9.]+)\.exe", read(*doc))
            self.assertTrue(names, doc)
            self.assertEqual({version}, set(names), doc)

    def test_the_smartscreen_steps_are_in_arabic(self):
        for doc in (("packaging", "README-test-build.txt"), ("README.md",)):
            text = read(*doc)
            self.assertIn("More info", text, doc)
            self.assertIn("Run anyway", text, doc)
            self.assertIn("SmartScreen", text, doc)
            self.assertIn("دوّر على تحديث", read("packaging", "README-test-build.txt"))


class Release027Tests(unittest.TestCase):
    """0.27 «جارفيس» (Task 21): the version, the README section, the runbook, and «بتعلّم» moved to 0.28."""

    def test_the_version_is_0_48_0_everywhere(self):
        self.assertIn("<Version>0.48.0</Version>", read("Directory.Build.props"))
        self.assertIn('"version": "0.48.0"', read("packaging", "mcpb", "manifest.json"))
        self.assertIn('Version = "0.48.0"', read("src", "Sahar.Core", "CoreInfo.cs"))

    def test_the_readme_says_what_is_new_in_0_48_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.48.0", "What's new in 0.48.0", "test build 0.48.0", "Sahar-Setup-0.48.0.exe"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.48.0", 1)[1].split("شو الجديد بـ 0.47.0", 1)[0]
        en = text.split("What's new in 0.48.0", 1)[1].split("What's new in 0.47.0", 1)[0]
        # the keys, the corner, she lives there, the staff, the quiet hours, nobody plays at work, what is not there yet, not tried yet
        for needle in ("بالكيبورد", "ضو لكل جزيرة", "عايشة بالجزيرة", "بيسلّمو عليك", "الأذان", "ما بيعملو حالن عم يشتغلو", "الحوت (البرمجة) موظفينو لسا واقفين", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("keyboard", "light for every island", "lives on the island", "greet you", "call to prayer", "Nobody plays at work", "the staff still keep their places", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_47_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.47.0", "What's new in 0.47.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.47.0", 1)[1].split("شو الجديد بـ 0.46.0", 1)[0]
        en = text.split("What's new in 0.47.0", 1)[1].split("What's new in 0.46.0", 1)[0]
        # travel, on foot, one step back, her own evening, nobody plays at work, what is not there yet, not tried yet
        for needle in ("المس أي جزيرة", "بتمشي", "Esc", "مزاجها الحقيقي", "مرتاحين", "القصر من جوّا", "الرفوف فاضية", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("click any island", "walk", "Esc", "real mood", "at rest", "Inside her palace", "shelves stay empty", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_46_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.46.0", "What's new in 0.46.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.46.0", 1)[1].split("شو الجديد بـ 0.45.0", 1)[0]
        en = text.split("What's new in 0.46.0", 1)[1].split("What's new in 0.45.0", 1)[0]
        # the way in and back, the clicks that keep their meaning, what is not there yet, the check, not tried yet
        for needle in ("كبسة وحدة", "Esc", "زعلانة", "صور من بعيد", "افحصي حالك", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("one click", "Esc", "sulks", "pictures from afar", "Check yourself", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_45_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.45.0", "What's new in 0.45.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.45.0", 1)[1].split("شو الجديد بـ 0.44.0", 1)[0]
        en = text.split("What's new in 0.45.0", 1)[1].split("What's new in 0.44.0", 1)[0]
        # one card with every question, his no, one file with its sources, after a restart, the speed and when not, the muted microphone, the measure, not tried yet
        for needle in ("بالحرف", "ما بيطلع شي", "مصدرها", "الصندوق", "29 ثانية", "بتضل بطيئة", "مكتوم", "21 وصلوا", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("word for word", "nothing leaves this PC", "its source", "from the box", "29 seconds", "stays slow", "muted", "21 reached", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_44_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.44.0", "What's new in 0.44.0"):
            self.assertIn(needle, text)
        self.assertNotIn("النسخة الجاية", text)   # the notes of the next version got their number
        ar = text.split("شو الجديد بـ 0.44.0", 1)[1].split("شو الجديد بـ 0.43.2", 1)[0]
        en = text.split("What's new in 0.44.0", 1)[1].split("What's new in 0.43.2", 1)[0]
        # the shortcut and what dictation never does, the card with its slow first time, what she still gets wrong, the brain with its price, not tried yet
        for needle in ("Ctrl+Alt+D", "كلمة سر", "كرت الشاشة", "من 10 لـ 25", "لسا بتغلط", "143 بدل 114", "أبطأ", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("Ctrl+Alt+D", "password field", "graphics card", "10 to 25", "still gets words wrong", "143 of 156", "slower", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_43_2_honestly(self):
        text = read("packaging", "README-test-build.txt")
        ar = text.split("شو الجديد بـ 0.43.2", 1)[1].split("شو الجديد بـ 0.43.1", 1)[0]
        en = text.split("What's new in 0.43.2", 1)[1].split("What's new in 0.43.1", 1)[0]
        # side by side and when not, the quota, too fast is not spent, the island, the search that stuck, and what was not tried yet
        for needle in ("سوا", "حوالي 17", "عقلها الكبير", "بينطر دقيقة", "المقر", "عالق", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("at once", "about 17", "own big brain", "waits a minute", "Headquarters", "stuck", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_43_1_honestly(self):
        text = read("packaging", "README-test-build.txt")
        ar = text.split("شو الجديد بـ 0.43.1", 1)[1].split("شو الجديد بـ 0.43.0", 1)[0]
        en = text.split("What's new in 0.43.1", 1)[1].split("What's new in 0.43.0", 1)[0]
        # the leave for each search and what stays shut, the light page with its measure, the slow line, and what was not tried yet
        for needle in ("محلي فقط", "ابعت سؤالك لباحث أونلاين هالمرة؟", "باب Claude", "الصفحة الخفيفة", "النت بطيء", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("Local only", "each time", "Claude's door", "light page", "slow line", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_43_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        ar = text.split("شو الجديد بـ 0.43.0", 1)[1].split("شو الجديد بـ 0.42.0", 1)[0]
        en = text.split("What's new in 0.43.0", 1)[1].split("What's new in 0.42.0", 1)[0]
        # the live island, hearing beside a video, the timer, the page's address, what is written and not said, and what was not tried yet
        for needle in ("المقر", "فيديو", "المؤقت", "عنوان الصفحة", "كتبتلك شو شفت", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("research island", "video", "timer", "page's address", "writes the answer", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_42_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        ar = text.split("شو الجديد بـ 0.42.0", 1)[1].split("شو الجديد بـ 0.41.4", 1)[0]
        en = text.split("What's new in 0.42.0", 1)[1].split("What's new in 0.41.4", 1)[0]
        # the ear, the eyes, the timer, the diary, his privacy, and what was not tried yet
        for needle in ("أول كلمة قلتها", "اسم البرنامج", "المؤقت", "دفترها", "محلي فقط", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("your first word", "program's name", "timer", "diary", "«محلي فقط»", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_41_4_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.41.4", "What's new in 0.41.4"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.41.4", 1)[1].split("شو الجديد بـ 0.41.3", 1)[0]
        en = text.split("What's new in 0.41.4", 1)[1].split("What's new in 0.41.3", 1)[0]
        # warm while he types, the load never thrown away, online tools back, the archive button, what did not change
        for needle in ("وانت عم تكتب", "ينرمى", "العقل الأونلاين", "الأرشيف فاضي", "أول كلمة", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("while you type", "thrown away", "online brain", "archive is empty", "first word", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_41_3_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.41.3", "What's new in 0.41.3"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.41.3", 1)[1].split("شو الجديد بـ 0.41.2", 1)[0]
        en = text.split("What's new in 0.41.3", 1)[1].split("What's new in 0.41.2", 1)[0]
        # the frozen timer card, the dance, the knock, what waits for the HQ, not tried yet
        for needle in ("المؤقت", "ارقصي", "شاشة كاملة", "المقر", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("timer", "dance", "fullscreen", "later", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_41_2_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.41.2", "What's new in 0.41.2"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.41.2", 1)[1].split("شو الجديد بـ 0.41.1", 1)[0]
        en = text.split("What's new in 0.41.2", 1)[1].split("What's new in 0.41.1", 1)[0]
        # a chat-only brain no longer swallows commands, tool brains unchanged, the online limit said, not tried yet
        for needle in ("19 من 30", "بس حكي", "محلّل", "ما تغيّر شي", "حد معروف", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("19 of 30", "chat only", "parser", "nothing changed", "Known limit", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_41_1_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.41.1", "What's new in 0.41.1"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.41.1", 1)[1].split("شو الجديد بـ 0.41.0", 1)[0]
        en = text.split("What's new in 0.41.1", 1)[1].split("What's new in 0.41.0", 1)[0]
        # the quick bench no longer marks the big brain chat-only, the saved wrong mark heals, a real failure stays, not tried yet
        for needle in ("فحص سرعة قصير", "بس حكي", "مؤقت", "جرّبيني", "بتتصلّح لحالها", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("quick speed bench", "chat only", "timer", "full", "fixed by itself", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_41_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.41.0", "What's new in 0.41.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.41.0", 1)[1].split("شو الجديد بـ 0.40.0", 1)[0]
        en = text.split("What's new in 0.41.0", 1)[1].split("What's new in 0.40.0", 1)[0]
        # the privacy place: for good from the archive only, «فضّي الأرشيف» with the counts, settings only, nothing live directly,
        # the honest limit (gone from her and her files, not a disk wipe), and the log holds kinds and counts
        for needle in ("امسح نهائياً", "فضّي الأرشيف", "الخصوصية", "من الإعدادات بس", "ما بترجع", "بقايا مشفّرة", "النوع والعدد"):
            self.assertIn(needle, ar)
        for needle in ("for good", "empty the archive", "Privacy", "settings app only", "does not come back", "encrypted leftovers", "kind and count"):
            self.assertIn(needle, en)
        for overclaim in ("ما بيضل أثر أبداً", "no trace at all"):
            self.assertNotIn(overclaim, text)

    def test_the_readme_says_what_is_new_in_0_40_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.40.0", "What's new in 0.40.0"):
            self.assertIn(needle, text)

    def test_the_readme_says_what_is_new_in_0_39_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.39.0", "What's new in 0.39.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.39.0", 1)[1].split("شو الجديد بـ 0.38.0", 1)[0]
        en = text.split("What's new in 0.39.0", 1)[1].split("What's new in 0.38.0", 1)[0]
        # 2هـ-2: nothing of his memory is deleted (struck, archived, restorable), the weekly tidy asks in the box and changes nothing by itself,
        # the memory department's exam, the provisional staff lines, the word-not-meaning limit, what the GitHub test covers (fakes), and what is
        # not checked on a real laptop yet (the tidy, the exam, and all of 2هـ-1's laptop list)
        for needle in ("الأرشيف", "رجّعيها", "ما بيغيّر شي لحالو", "عقلها المحلي بس", "امتحني قسم الذاكرة", "مؤقتة", "عن الشغل", "بالكلمات مش بالمعنى",
                       "اختبار GitHub بيغطّي", "نسخ وهمية", "لابتوب حقيقي", "التنظيف الأسبوعي", "2هـ-1"):
            self.assertIn(needle, ar)
        for word in ("الرؤساء", "رئيس"):   # one name: «القادة» / «قائد»
            self.assertNotIn(word, ar)
        for needle in ("never deleted", "changes nothing", "local brain only", "provisional", "by words, not by meaning", "The GitHub test covers",
                       "fakes", "real laptop", "exam"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_38_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.38.0", "What's new in 0.38.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.38.0", 1)[1].split("شو الجديد بـ 0.37.0", 1)[0]
        en = text.split("What's new in 0.38.0", 1)[1].split("What's new in 0.37.0", 1)[0]
        # 2هـ-1: the security department (it only marks and counts, changes nothing), its exam only when he asks (his laptop),
        # the meeting without Hermes, what the GitHub test covers (fakes), and what is not checked on a real laptop yet
        for needle in ("قسم الأمن", "امتحني قسم الأمن", "ما بيغيّر إعداد", "اجتماع القادة", "ما بيحتاج هيرمز", "اختبار GitHub بيغطّي", "نسخ وهمية",
                       "لابتوب حقيقي", "«جرّبيني»", "الفحص التاني", "توقيت الاجتماع"):
            self.assertIn(needle, ar)
        for word in ("الرؤساء", "رئيس"):   # one name: «القادة» / «قائد»
            self.assertNotIn(word, ar)
        for needle in ("security department", "changes no setting", "no longer needs Hermes", "The GitHub test covers", "fakes", "real laptop",
                       "second check", "meeting's own timer", "never on GitHub"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_37_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.37.0", "What's new in 0.37.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.37.0", 1)[1].split("شو الجديد بـ 0.36.0", 1)[0]
        en = text.split("What's new in 0.37.0", 1)[1].split("What's new in 0.36.0", 1)[0]
        # 2د: the research department and his report with checked sources, the exam only when he asks (his laptop), the
        # leaders' weekly meeting on her local brain whose questions run nothing, and what is not checked yet
        for needle in ("قسم البحث", "امتحان", "اجتماع القادة", "قائد القسم", "ما بيشغّل شي", "لابتوب حقيقي", "توقيت الاجتماع", "فتح التقرير بالمتصفح"):
            self.assertIn(needle, ar)
        for word in ("الرؤساء", "رئيس"):   # one name, as the UI and her line say it: «القادة» / «قائد»
            self.assertNotIn(word, ar)
        for needle in ("research department", "exam", "meeting", "runs nothing", "real laptop", "meeting's own timer", "opening the report"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_36_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.36.0", "What's new in 0.36.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.36.0", 1)[1].split("شو الجديد بـ 0.35.0", 1)[0]
        en = text.split("What's new in 0.36.0", 1)[1].split("What's new in 0.35.0", 1)[0]
        # 2ب: what «الصندوق» is, a waiting question lasts 24 hours and outlives a restart, one yes runs once,
        # a yes to a dead question does nothing, and what is not checked yet
        for needle in ("الصندوق", "24 ساعة", "مرة وحدة", "ما بيعمل شي", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("the box", "24 hours", "restart", "only once", "does nothing", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_35_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.35.0", "What's new in 0.35.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.35.0", 1)[1].split("شو الجديد بـ 0.34.1", 1)[0]
        en = text.split("What's new in 0.35.0", 1)[1].split("What's new in 0.34.1", 1)[0]
        # 2ج: the online brain has her tools, the same guard, his content never online, and what is not checked yet
        for needle in ("أدواتها", "نفس الحارس", "ما بيطلعوا عالنت", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("her tools", "same guard", "never go online", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_34_1_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.34.1", "What's new in 0.34.1"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.34.1", 1)[1].split("شو الجديد بـ 0.34.0", 1)[0]
        en = text.split("What's new in 0.34.1", 1)[1].split("What's new in 0.34.0", 1)[0]
        # the stuck clicks (bug 1) are fixed, and his visible windows' capture choice is kept
        for needle in ("الكبسات", "التصوير"):
            self.assertIn(needle, ar)
        for needle in ("stuck clicks", "screen capture"):
            self.assertIn(needle, en)
        # the larger ear (his own download) is for when Groq cannot be reached; her name stays on the small one
        for needle in ("ggml-large-v3-turbo-q5_0.bin", "574", "Groq"):
            self.assertIn(needle, ar)
            self.assertIn(needle, en)
        # his folder for the big files (09/12: «كلشي بدي يكون بالقرص d»); nothing moves when it cannot all move
        for needle in (r"D:\Sahar", "النماذج", "ما بتنقل شي"):
            self.assertIn(needle, ar)
        for needle in (r"D:\Sahar", "Models", "nothing moves"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_34_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.34.0", "What's new in 0.34.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.34.0", 1)[1].split("شو الجديد بـ 0.33.0", 1)[0]
        en = text.split("What's new in 0.34.0", 1)[1].split("What's new in 0.33.0", 1)[0]
        # the stuck clicks are not fixed, and the live checks wait for his laptop
        for needle in ("الكبسات", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("clicks", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_33_0_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.33.0", "What's new in 0.33.0"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.33.0", 1)[1].split("شو الجديد بـ 0.32.1", 1)[0]
        en = text.split("What's new in 0.33.0", 1)[1].split("What's new in 0.32.1", 1)[0]
        # bugs 3 and 4 are found, not fixed; and the live checks wait for his laptop
        for needle in ("المرحلة الجاية", "لابتوب حقيقي"):
            self.assertIn(needle, ar)
        for needle in ("next phase", "real laptop"):
            self.assertIn(needle, en)

    def test_the_readme_says_what_is_new_in_0_32_1_honestly(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.32.1", "What's new in 0.32.1", "«افتحي", "«دوّري"):
            self.assertIn(needle, text)
        ar = text.split("شو الجديد بـ 0.32.1", 1)[1].split("شو الجديد بـ 0.32.0", 1)[0]
        en = text.split("What's new in 0.32.1", 1)[1].split("What's new in 0.32.0", 1)[0]
        # what is not tried on a real laptop yet: the answer time on his GPU and reading his Chrome
        for needle in ("لابتوب حقيقي", "كرت الشاشة", "كرومك"):
            self.assertIn(needle, ar)
        for needle in ("real laptop", "graphics card", "your Chrome"):
            self.assertIn(needle, en)
        # owner changes (spec §12): no daily count; the settings page itself still never goes online
        for untrue in ("60 بحث", "بحث باليوم"):
            self.assertNotIn(untrue, ar)
        for untrue in ("60 a day", "60 searches", "searches a day"):
            self.assertNotIn(untrue, en)
        self.assertIn("صفحة الإعدادات نفسها ما بتطلع عالنت", ar)
        self.assertIn("The settings page itself still never goes online", en)

    def test_the_readme_says_what_is_new_in_0_32_0(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.32.0", "What's new in 0.32.0", "اسمحيلي افتح صفحات الويب"):
            self.assertIn(needle, text)

    def test_local_only_never_promises_that_nothing_leaves(self):
        text = read("packaging", "README-test-build.txt")
        for untrue in ("«محلي فقط»: ولا كلمة", "«محلي فقط» (nothing leaves"):
            self.assertNotIn(untrue, text)

    def test_the_readme_says_what_is_new_in_0_31_0(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.31.0", "What's new in 0.31.0", "استقلاليتي"):
            self.assertIn(needle, text)

    def test_the_readme_says_what_is_new_in_0_30_0(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.30.0", "What's new in 0.30.0", "راقبيلي هالصفحة"):
            self.assertIn(needle, text)

    def test_the_readme_says_what_is_new_in_0_29_0(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.29.0", "What's new in 0.29.0", "«خلص»"):
            self.assertIn(needle, text)

    def test_the_readme_says_what_is_new_in_0_28_0(self):
        text = read("packaging", "README-test-build.txt")
        for needle in ("شو الجديد بـ 0.28.0", "What's new in 0.28.0", "«مهاراتي»", "639"):
            self.assertIn(needle, text)
        self.assertIn("PdfPig", read("packaging", "THIRD-PARTY.txt"))

    def test_the_readme_says_what_is_new_in_0_27_0(self):
        text = read("packaging", "README-test-build.txt")
        self.assertIn("شو الجديد بـ 0.27.0", text)
        self.assertIn("What's new in 0.27.0", text)
        self.assertIn("«sahar_jobs»", text)

    def test_the_runbook_has_the_exact_settings_and_the_checks(self):
        text = read("docs", "hermes", "sahar-research-profiles.md")
        for needle in ("sahar-research-local", "platform_toolsets.api_server", "memory.memory_enabled",
                       "memory.user_profile_enabled", "agent.max_turns", "web.search_backend", "ddgs",
                       "http://127.0.0.1:8650/v1", "/p/sahar-research/v1/toolsets", "/p/sahar-research-local/v1/toolsets",
                       "/health", "✔ كل شي تمام", "آخر فحص"):
            self.assertIn(needle, text)

    def test_the_runbook_uses_the_copy_button_for_the_relay_key(self):
        text = read("docs", "hermes", "sahar-research-profiles.md")
        self.assertIn("انسخ مفتاح الوصلة المحلية", text)
        self.assertNotIn("ما في أي صفحة", text)

    def test_the_news_names_the_copy_button_and_no_dropped_fix(self):
        text = read("packaging", "README-test-build.txt")
        self.assertIn("انسخ مفتاح الوصلة المحلية", text)
        self.assertIn("Copy the local link key", text)
        self.assertNotIn("560 ميغا", text)   # fix 8 (the smaller vision file) was cancelled, so no news line may claim it
        self.assertNotIn("560 MB", text)
        self.assertNotIn("mmproj", text)
        self.assertIn("بس الهز القوي وهي مسحوبة بيعمل رد فعل", text)
        self.assertIn("only a strong shake while she is dragged makes her react", text)

    def test_the_runbook_never_asks_for_a_key_in_chat(self):
        text = read("docs", "hermes", "sahar-research-profiles.md")
        self.assertIn("**ما في مفتاح بالشات أبداً.**", text)
        self.assertIn("الإعدادات ← «العقل أونلاين» ← «هيرمز» ← خانة المفتاح", text)   # final fix wave S1: the keys live there
        self.assertNotIn("«شغلي» ← «هيرمز»", text)
        self.assertIn("`.env` تبع الملف", text)

    def test_the_runbook_never_prints_a_profile_s_keys(self):
        text = read("docs", "hermes", "sahar-research-profiles.md")
        self.assertIn("ما بتشغّل `config show`", text)
        self.assertIn("`config get", text)
        # final fix wave I3(b): masked input that works on Windows PowerShell 5.1 (no -MaskInput there)
        self.assertIn("Read-Host -AsSecureString", text)
        self.assertIn("SecureStringToBSTR", text)
        self.assertIn("ZeroFreeBSTR", text)
        self.assertIn("$PSVersionTable", text)
        self.assertNotIn("-MaskInput", text)
        # `config show` may be named only to forbid it: every line that has it also says «مو» / «ما» / «ممنوع»
        for line in text.splitlines():
            if "config show" in line:
                self.assertTrue(any(w in line for w in ("مو `config show`", "ما `config show`", "ما بتشغّل `config show`")), line)
        self.assertNotIn('Read-Host "المفتاح"\n', text)

    def test_the_runbook_covers_the_final_fix_wave(self):
        text = read("docs", "hermes", "sahar-research-profiles.md")
        # (a) multiplexed profile routes, and each named profile's OWN key (never the default one)
        for needle in ("gateway.multiplex_profiles", "API_SERVER_KEY", "~/.hermes/profiles/sahar-research/.env",
                       "~/.hermes/profiles/sahar-research-local/.env", "401"):
            self.assertIn(needle, text)
        # (c) native Windows or WSL2, and what a NAT-mode WSL2 means for the local profile
        for needle in ("WSL2", "networkingMode=mirrored", "127.0.0.1:8650"):
            self.assertIn(needle, text)
        # (d) the 5-question trial needs today's budget at 50 (or spread over days)
        self.assertIn("50", text)
        self.assertIn("«كم طلب باليوم»", text)
        # the check as it is now: the documented run features, one result per profile, «افحص هلق»
        for needle in ("run_submission", "run_status", "run_events_sse", "run_stop", "«افحص هلق»", "enabled"):
            self.assertIn(needle, text)
        self.assertNotIn("فيها runs", text)

    def test_learning_moved_to_0_28(self):
        plans = os.path.join(ROOT, "docs", "superpowers", "plans")
        self.assertFalse(os.path.exists(os.path.join(plans, "2026-11-30-sahar-0.27-learning.md")))
        text = read("docs", "superpowers", "plans", "2026-11-30-sahar-0.28-learning.md")
        self.assertIn("# Sahar 0.28 «بتعلّم»", text)
        self.assertIn("«شو الجديد بـ 0.28.0»", text)
        self.assertNotIn("0.27.0", text.replace("once 0.27.0 is published", ""))

    def test_the_roadmap_names_0_27_0(self):
        self.assertIn("0.27.0", read("docs", "roadmap", "2026-11-30-sahar-jarvis-roadmap.md"))


if __name__ == "__main__":
    unittest.main()
