---
target: Orynivo desktop Dashboard and shared shell
total_score: 25
max_score: 40
na_heuristics: 
p0_count: 0
p1_count: 2
target_identity: "file:/home/bschlaac/projects/c#/Orynivo/Orynivo/MainWindow.axaml"
target_fingerprint: "sha256:40c222bebfb9d7dd0e43faa8315a8ce1177f8a3c9c3ddf6b48deb19f0fb58d05"
target_path: "/home/bschlaac/projects/c#/Orynivo/Orynivo/MainWindow.axaml"
timestamp: 2026-12-05T14-31-49Z
slug: orynivo-mainwindow-axaml
---
Method: dual-agent (A: recritique_design · B: recritique_evidence)

# Orynivo desktop interface re-evaluation

Scope: Dashboard and shared shell at a37296f, including first run, search and
browsing. Native German Linux test profile with synthetic media.

| Heuristic | Previous | Current |
| --- | ---: | ---: |
| System status | 3 | 3 |
| Match to listeners' expectations | 3 | 3 |
| User control | 3 | 2 |
| Consistency | 3 | 3 |
| Error prevention | 2 | 2 |
| Recognition | 2 | 3 |
| Efficiency | 3 | 2 |
| Visual hierarchy | 2 | 2 |
| Recovery | 2 | 3 |
| Help | 2 | 2 |
| **Total** | **25** | **25** |

All five original priorities were implemented. Search scope, direct replay,
keyboard playback and contextual setup improve specific tasks. The lower
control and efficiency ratings reflect newly documented pre-existing problems.
Listening history, artwork and persistent playback anchor the music experience.

1. **P1. Random playback replaces the queue.** Preserve the queue or disclose
   replacement and offer a way to restore it.
2. **P1. Dashboard statistics obscure Up Next.** The button receives focus
   behind the stats, and tiles clip. Let controls and stats wrap or stack.
3. **P2. Empty Dashboard prioritizes playback.** Surface the setup action
   in the main area when there are no sources.
4. **P2. Search badges obscure provenance.** The L badge expands to Lokal on
   hover. Expose meaningful labels without relying on pointer hover.
5. **P2. Search result layout wastes space.** Empty tables push other categories
   down and Duration is clipped. Condense empty groups and show failures once.

Keyboard users can trigger replay but encounter an obscured Up Next focus stop.
New listeners see a stronger setup path in Tracks than in Dashboard. Listeners
with several sources can see the search scope but still need to decode badges.
