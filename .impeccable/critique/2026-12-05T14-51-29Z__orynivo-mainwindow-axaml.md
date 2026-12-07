---
target: Orynivo desktop Dashboard and shared shell
total_score: 28
max_score: 40
na_heuristics:
p0_count: 0
p1_count: 2
target_identity: "file:/home/bschlaac/projects/c#/Orynivo/Orynivo/MainWindow.axaml"
target_fingerprint: "sha256:8a1844c1bae5bf3f5eb0cee76781329724feb13270ec17b6ef313cadebe6c84c"
target_path: "/home/bschlaac/projects/c#/Orynivo/Orynivo/MainWindow.axaml"
timestamp: 2026-12-05T14-51-29Z
slug: orynivo-mainwindow-axaml
---

# Orynivo desktop interface re-evaluation

Method: dual-agent (A: design_phase2 · B: evidence_phase2)

Scope covers Dashboard, the shared shell, Up Next, and library search at 1131ff4
using German Linux profiles with synthetic media.

| Heuristic                        | Previous | Current |
| -------------------------------- | -------: | ------: |
| System status                    |        3 |       3 |
| Match to listeners' expectations |        3 |       3 |
| User control                     |        2 |       3 |
| Consistency                      |        3 |       3 |
| Error prevention                 |        2 |       3 |
| Recognition                      |        3 |       3 |
| Efficiency                       |        2 |       2 |
| Visual hierarchy                 |        2 |       3 |
| Recovery                         |        3 |       3 |
| Help                             |        2 |       2 |
| **Total**                        |   **25** |  **28** |

The five previous fixes were verified. Random playback kept the two queued
entries. Up Next stayed visible and keyboard-accessible on the narrow Dashboard.
First run surfaced setup. Search showed source and duration, consolidated empty
results, and retained local results during a remote failure with retry.

1. **P1. The shared header clips at narrow widths.** At 800 × 600, switching
   between search and Up Next exposes clipped titles and controls. Wrap the
   header, protect search field width, and move secondary actions to a menu.
2. **P1. Up Next gives too little room to track identity.** At 800 × 600 and
   1100 × 760, key columns lose space while secondary columns remain visible.
   Reserve width for title and artist and collapse secondary metadata first.
3. **P2. Empty Dashboard panels compete with setup.** Reveal modules once they
   have usable content. The setup action is visible and keyboard-accessible.
4. **P2. Partial search failure identifies a count.** Show the affected
   libraries by display name to help listeners with multiple sources.
