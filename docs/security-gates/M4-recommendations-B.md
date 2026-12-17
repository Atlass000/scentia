# Security gate: recommendation engine, slice B ("For you")

Red team / blue team by the same team on our own code. Not an independent penetration test (that is M7).

| # | Attack (red) | Defence (blue) | Evidence |
|---|---|---|---|
| RT-RB-a | Read recommendations without signing in | The endpoint is under the deny-by-default policy; the user id comes only from the session | `Recommendations_need_a_signed_in_user` (401); architecture test lists anonymous endpoints and this is not one |
| RT-RB-b | Learn another user's taste (IDOR) | No user id is accepted from input; the favorites are fetched for the session's user only | `Recommendations_follow_the_users_own_favorites_and_say_why`: a second user with a different taste never sees the first user's items and the other way round |
| RT-RB-c | Use the endpoint to drain the catalog | `me` rate limit, at most 20 results, no paging, candidates capped at 500, at most 50 favorites and 12 profile notes are used | Endpoint and `Recommender` constants, `Without_favorites_the_list_is_empty_and_bad_input_is_refused` |
| RT-RB-d | Bypass plan limits through this endpoint | It reads our own database only and costs no search; the plan limits for searches, favorites and history are unchanged and still enforced where they were | Design decision recorded with the owner (every plan may use it) |
| RT-RB-e | Personal data piling up | The taste profile is computed per request and never stored; nothing new to export or erase | `docs/DATA_PRIVACY.md` row added |
| RT-RB-f | Script through a recommended fragrance's text | Rendered as text by React | e2e: `with favorites it lists recommendations, says why, and escapes their text` (also axe) |
| RT-RB-g | Modules coupling | Catalog asks for favorites through `IFavoriteSource` in Contracts; Library implements it | Architecture tests still pass |

Open: recommendations get better with more favorites and a bigger catalog; the thresholds (2 shared notes, score 0.1) are first guesses to tune with pilot feedback.
