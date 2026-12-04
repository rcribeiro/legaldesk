#!/bin/sh
# Tests .claude/hooks/require-agent-model.sh: feeds sample hook input and checks the exit codes.
hook="$(dirname "$0")/../.claude/hooks/require-agent-model.sh"
fail=0
check() { # expected description json
  printf '%s' "$3" | sh "$hook" >/dev/null 2>&1; rc=$?
  if [ "$rc" != "$1" ]; then echo "FAIL: $2 (exit $rc, expected $1)"; fail=1; fi
}
check 2 "no model, no type" '{"tool_name":"Agent","tool_input":{"prompt":"x"}}'
check 2 "general-purpose, no model" '{"tool_name":"Agent","tool_input":{"subagent_type":"general-purpose","prompt":"x"}}'
check 0 "explicit model, labelled" '{"tool_name":"Agent","tool_input":{"model":"sonnet","description":"[Sonnet] Re-review #296","prompt":"x"}}'
check 2 "explicit model, no label" '{"tool_name":"Agent","tool_input":{"model":"sonnet","description":"Re-review #296","prompt":"x"}}'
check 2 "label names another model" '{"tool_name":"Agent","tool_input":{"model":"sonnet","description":"[Opus] Re-review #296","prompt":"x"}}'
check 0 "our type, labelled" '{"tool_name":"Agent","tool_input":{"subagent_type":"billing-builder","description":"[Opus] Build x","prompt":"x"}}'
check 2 "our type, no label" '{"tool_name":"Agent","tool_input":{"subagent_type":"billing-builder","description":"Build x","prompt":"x"}}'
check 0 "lookup type" '{"tool_name":"Task","tool_input":{"subagent_type":"lookup","description":"[Haiku] Find x","prompt":"x"}}'
check 0 "fable" '{"tool_name":"Agent","tool_input":{"subagent_type":"fable-reviewer","description":"[Fable] Second review"}}'
check 0 "fork, any label" '{"tool_name":"Agent","tool_input":{"subagent_type":"fork","description":"[Opus] Side task","prompt":"x"}}'
check 2 "fork, no label" '{"tool_name":"Agent","tool_input":{"subagent_type":"fork","description":"Side task","prompt":"x"}}'
check 0 "parse error allows" 'not json'
[ "$fail" = 0 ] && echo "require-agent-model hook: ok"
exit $fail
