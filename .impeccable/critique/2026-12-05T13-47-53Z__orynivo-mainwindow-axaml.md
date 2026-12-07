---
target: Orynivo desktop Dashboard and shared shell
total_score: 25
max_score: 40
na_heuristics:
p0_count: 0
p1_count: 3
target_identity: "file:/home/bschlaac/projects/c#/Orynivo/Orynivo/MainWindow.axaml"
target_fingerprint: "sha256:7e4009ce38b4d1d2b535729eb1c299af8385246f1d7962f8f14b33ea6f86b882"
target_path: "/home/bschlaac/projects/c#/Orynivo/Orynivo/MainWindow.axaml"
timestamp: 2026-12-05T13-47-53Z
slug: orynivo-mainwindow-axaml
---

# Orynivo desktop interface critique

The Dashboard feels specific to a music library because it draws on listening
history, artwork, and collection data. Its strongest shared elements are the
persistent player, visible navigation selection, and album artwork/table modes.

## Priorities

1. **P1. Put first-playback setup in the empty Tracks view.** The current
   isolated German build shows an empty grid and a Profile Name dialog. The
   media choices sit in the scrolling sidebar. Put the existing local-folder and
   server actions in the main view and show the data-transfer choice only when
   there is data to transfer.
2. **P1. Make Recently Played playable from the keyboard.** Add a real Play
   button with a visible focus state and a localized name that includes the
   track. The current card plays on pointer release and shows Play on hover.
3. **P1. Show search scope.** The same generic Search label covers unified
   library search and server-scoped search. Show the scope before typing and
   retain it in the results.
4. **P2. Give Dashboard a direct replay action.** Surface one recent playable
   item near the top. Up Next and random playback currently appear in multiple
   places. Preserve the music history and listening statistics.
5. **P2. Reclaim library browsing space.** Move persistent Albums and Tracks
   intro copy into empty states or contextual help.

## Heuristic scores

| Heuristic                        |     Score |
| -------------------------------- | --------: |
| System status                    |         3 |
| Match to listeners' expectations |         3 |
| User control                     |         3 |
| Consistency                      |         3 |
| Error prevention                 |         2 |
| Recognition                      |         2 |
| Efficiency                       |         3 |
| Visual hierarchy                 |         2 |
| Recovery                         |         2 |
| Help                             |         2 |
| **Total**                        | **25/40** |

A keyboard listener can reach named transport controls but lacks a direct
keyboard replay action on Recently Played cards. A multi-source collector sees
the same search field across scopes and terse source badges on mixed results.
First-run setup has separate October acceptance evidence.

The assessment used current source, staged August captures, and a live first-run
capture in an isolated Linux profile. The score is provisional. The detector
yielded zero pattern matches, with no meaningful native runtime accessibility or
layout coverage.
