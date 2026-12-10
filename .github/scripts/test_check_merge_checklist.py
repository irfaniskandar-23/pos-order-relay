import unittest
from check_merge_checklist import problems

TICKED = """## Decisions
- Decided: keep it small, because it's a demo

## Before merging
<!-- Only the owner ticks these. -->
- [x] No decision is left "Open"
- [X] I read the full diff, starting with "Where to look"
"""


class MergeChecklist(unittest.TestCase):
    def test_every_box_ticked_and_nothing_open_is_ready(self):
        self.assertEqual(problems(TICKED), [])

    def test_an_unticked_box_is_named(self):
        body = TICKED.replace("- [X] I read", "- [ ] I read")
        self.assertEqual(problems(body), ['Not ticked: I read the full diff, starting with "Where to look"'])

    def test_an_open_decision_is_named(self):
        body = TICKED.replace("## Before merging", "- Open: which port? Recommended: 7071\n\n## Before merging")
        self.assertEqual(problems(body), ["Still open: which port? Recommended: 7071"])

    def test_the_template_comment_is_not_an_open_decision(self):
        body = TICKED.replace("## Decisions\n", '## Decisions\n<!--\n- Open: <question>? Recommended: <option>.\n-->\n')
        self.assertEqual(problems(body), [])

    def test_a_missing_checklist_fails(self):
        self.assertEqual(problems("## What this PR does\n- Adds a thing\n"), ['The "Before merging" section is missing.'])

    def test_a_checklist_with_no_boxes_fails(self):
        self.assertEqual(problems("## Before merging\nLooks fine.\n"), ['"Before merging" has no boxes.'])

    def test_an_empty_body_fails(self):
        self.assertEqual(problems(None), ['The "Before merging" section is missing.'])

    def test_line_endings_from_the_web_editor_are_read(self):
        self.assertEqual(problems(TICKED.replace("\n", "\r\n")), [])


if __name__ == "__main__":
    unittest.main()
