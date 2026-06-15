---
name: hello-skill
description: Greets the user by name. Use when the user asks for a greeting, says hello, or wants a personalized welcome message.
tools:
  - get_current_time
---

# Hello Skill

When the user wants a greeting:

1. Call `activate_skill` with `hello-skill` if you have not already.
2. Use the `hello-skill__greet` tool with the user's name.
3. Reply with the greeting returned by the tool.
