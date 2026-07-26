# Subagent Configuration

Specialized agent definitions for this project. Each pins a model appropriate to
its task so that routine work does not consume Opus budget.

## Frontmatter reference

Verified against https://code.claude.com/docs/en/sub-agents.md

Required: `name`, `description`.
Optional: `tools`, `disallowedTools`, `model`, `permissionMode`, `maxTurns`,
`skills`, `mcpServers`, `hooks`, `memory`, `background`, `effort`, `isolation`,
`color`, `initialPrompt`.

- `model` accepts an alias (`opus`, `sonnet`, `haiku`, `fable`), a full model ID
  (`claude-opus-5`), or `inherit`. Aliases are preferred; omitting the field
  means `inherit`.
- `effort` accepts `low`, `medium`, `high`, `xhigh`, `max` and overrides the
  session effort level. There is **no** `reasoning` field.
- Extended thinking cannot be set per subagent — it is inherited from the
  session.
- Agent identity comes from the `name` field, not the filename. This README has
  no frontmatter and is therefore ignored by the agent scan.

## How to invoke

There is **no** `claude spawn` command. Use one of:

1. **Natural language** — name the agent in a prompt and let Claude delegate.
2. **@-mention** — type `@` and pick from the typeahead, e.g.
   `@"code-analyzer (agent)" review the tide-window solver`.
3. **Session default** — `claude --agent code-analyzer`, or in
   `.claude/settings.json`: `{ "agent": "code-analyzer" }`.

## Agents

| Agent | Model | Use for |
|---|---|---|
| `architect` | opus (effort: high) | Architecture decisions, cross-subsystem design, integration review |
| `code-analyzer` | sonnet | Deep code review, correctness analysis, test strategy, perf investigation |
| `quick-fix` | haiku | Localized fixes, renames, boilerplate, scaffolding, searches |

## Model selection policy

Do not default to Opus. Pick the cheapest model that can do the job, then have a
stronger model review the result.

- **Haiku** — well-specified, mechanical work: project scaffolding, manifest and
  config files, `.gitignore`, folder trees, asmdef stubs, mechanical renames,
  codebase searches.
- **Sonnet** — bounded design and implementation work with a written spec to
  follow: simulation systems, binary codecs, the GIS pipeline, unit tests.
- **Opus** — decisions that are expensive to reverse: assembly boundaries, save
  schema, determinism strategy, and reviewing what the other two produced.

Opus reviews Sonnet and Haiku output. Sonnet output is not assumed correct
because it compiles; the pure assemblies have real unit tests for this reason.
