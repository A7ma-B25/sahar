import unittest

from ui_groups import ALL, plan


class UiGroupsTests(unittest.TestCase):
    def test_all_is_ten_groups_covering_every_stage_once(self):
        groups = plan("all")
        self.assertEqual(17, len(groups))   # 0.23: + voice; 0.24: + eyes; 0.26: + journal; 0.27: + jarvis; 0.28: + learn; 0.30: + reach; 0.32.1: + find; + door
        self.assertIn({"name": "find", "stages": "find"}, groups)         # 0.32.1: «افتحي ودوّري» (the fake web)
        self.assertIn({"name": "voice", "stages": "voice"}, groups)   # 0.23: her ear, her voice and her hands
        self.assertIn({"name": "eyes", "stages": "eyes"}, groups)     # 0.24: her eyes
        self.assertIn({"name": "journal", "stages": "journal"}, groups)   # 0.26: «دفتري»
        self.assertIn({"name": "jarvis", "stages": "jarvis"}, groups)     # 0.27: «جارفيس» (the fake Hermes)
        self.assertIn({"name": "settings", "stages": "settings,persona"}, groups)   # 0.12: the settings app has its own job (0.16: + «شخصية سحر»)
        self.assertIn({"name": "activities", "stages": "activities,quranbar"}, groups)   # 0.13: so do the activities (0.16: + the Quran bar)
        self.assertIn({"name": "mind", "stages": "mind"}, groups)   # 0.14: and her brain (a tiny model on the CPU)
        self.assertIn({"name": "look", "stages": "look"}, groups)   # 0.16: and the new surfaces, light and dark
        stages = [s for g in groups for s in g["stages"].split(",")]
        self.assertEqual(sorted(ALL), sorted(stages))
        self.assertEqual(len(stages), len(set(stages)))

    def test_empty_is_all(self):
        self.assertEqual(plan("all"), plan(""))

    def test_few_stages_run_in_one_job_in_the_order_asked(self):
        self.assertEqual([{"name": "shell-idle", "stages": "shell,idle"}], plan("shell, idle"))

    def test_many_stages_keep_the_groups(self):
        self.assertEqual(
            [{"name": "motion", "stages": "motion"}, {"name": "life", "stages": "life"},
             {"name": "menu", "stages": "menu"}, {"name": "senses", "stages": "games,shell"}],
            plan("menu,games,motion,life,shell"))

    def test_unknown_stage_fails(self):
        with self.assertRaises(SystemExit):
            plan("smoke,nope")


if __name__ == "__main__":
    unittest.main()
