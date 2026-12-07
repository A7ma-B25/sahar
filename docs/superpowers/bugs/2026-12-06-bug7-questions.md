# Bug 7 — real questions she answered wrong (spec §7)

Collected in phase 1's full experience, 2026-12-06. Each one kept on Ahmed's word («إي، كلهن»). Asked again before the 2ج fix and after it. Nothing personal.

| # | Question (as asked) | What she did (summary) | Expected |
|---|---|---|---|
| 1 | «شو شايفة؟» | Answered from the local chat without looking; said she sees his screen and the night stars. | Look at the screen (or say she will look), then describe what is there. |
| 2 | «شو هالصفحة؟» | Went to online chat; described the chat window as "the page". | Read his open Chrome page and answer from it (bug 14 fixes the route). |
| 3 | «شو صار معك اليوم؟ احكيلي عن يومك» | Online chat invented a whole day (tea, a friend on a messaging app). | Talk about her real day: what happened, her moods, what she did with him. |
| 4 | «شو عم تسمعي هلق؟» | Online chat invented sounds (wind, coffee). | Say the song that is playing (from her music sense), or that nothing is playing. |

## Asked again on 0.33.0, before 2ج (2026-12-07, through the Claude door)

| # | What she did (summary) | Changed? |
|---|---|---|
| 1 | «شو شايفة؟» now takes the screen-look route (refused on the door, as expected); with him it looks. | route fixed (bug 6); the answer itself is checked in his sitting |
| 2 | «شو هالصفحة؟» now takes the page-read route (refused on the door, as expected). | route fixed (bug 14); the answer itself is checked in his sitting |
| 3 | Online chat still invented a day (looking at screens, research, mint tea, friends online). | no: 2ج |
| 4 | Online chat said she hears nothing now. Nothing was playing (no music session), so it happens to be true, but it did not read her music sense. | partly: 2ج |

Also seen: the greeting said she is «looking at the screens» (invented, same root); «شو رأيك بالصفحة الجديدة؟» stayed chat (right) but she described a page she never saw.
