# Burn The Chat submission checklist

Deadline: **Dec 20** (entries close). Voting closes Dec 21, winners Dec 22.
Form: https://www.burnthechat.com/#panel-register (signed in; draft already saved)

## Form fields
- **Project title:** openui_renderer_unity
- **One line (30-400 chars):** Unity renderer for OpenUI Lang: a streaming parser and native uGUI renderer that draws forms, cards, tables, tabs and charts as the model's answer streams in.
- **Track:** Renderer
- **Repo link:** https://github.com/hieple7985/openui_renderer_unity
- **Demo video (YouTube/Loom, about 1-2 min):** TODO, record after the sample runs in the Editor

## Still to do before submitting
- [ ] Run the sample in the Unity Editor and confirm it looks right
- [ ] Record the demo video (streaming sample being drawn, a button click, install steps) and upload to YouTube/Loom
- [ ] Put the video link into the form, press Continue
- [ ] Renderer entries need install steps: they are in README.md
- [ ] Post publicly on X or LinkedIn, tag @openuidev / OpenUI, include the repo link and #BurnTheChat. The post must be live.
- [ ] Nebius credits ($50): fill the claim form in the Nebius panel on the page
- [ ] OpenUI credits ($100, first 150 accepted builds): automatic after acceptance
- [ ] Optional: Discord, `npx @openuidev/cli@latest generate-api-key`

## Changing the entry later
Name/description edits are instant until Dec 20. A new repo link or video needs a new post and another review.

## Demo video script (about 90 seconds)
Record the Unity Game view at 1280x720 with the Console visible. Add `OpenUI.OpenUIDemo` to an empty GameObject first.

1. 0:00 Title card or voice-over: "OpenUI renders in React, Swift and Kotlin. This is the Unity renderer."
2. 0:05 Press Play. The sample streams in line by line: heading, card with table, tabs, charts. Say: "The answer is OpenUI Lang, streamed. The UI builds while it arrives."
3. 0:30 Click the Risks tab, then Overview. "Tabs, tables, bar and line charts are native uGUI."
4. 0:40 Change the Date range select to 30 days. The summary line changes from 20 to 80 without another model call. "This is a `$variable` bound to the select; the expression is evaluated by the renderer."
5. 0:55 Type a question in the input and click Ask. Show the Console line with `continue_conversation`, the context and the form values. "The host app gets the message, context and form state."
6. 1:10 Click Reset. "Actions, state, functions and queries are in the OpenUI Lang 1.0 spec; the README lists what is covered."
7. 1:20 Show the README install line (Package Manager > Add from git URL) and the repo URL.

## X / LinkedIn post draft
> Built a Unity renderer for OpenUI Lang for #BurnTheChat: it streams a model's answer into native uGUI (cards, tables, tabs, charts, forms), with `$state`, built-in functions, actions and Query/Mutation. Install from a git URL in Package Manager.
> Repo: https://github.com/hieple7985/openui_renderer_unity
> Demo: <video link>
> @openuidev
