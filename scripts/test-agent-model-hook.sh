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
check 0 "explicit model" '{"tool_name":"Agent","tool_input":{"model":"sonnet","prompt":"x"}}'
check 0 "our type" '{"tool_name":"Agent","tool_input":{"subagent_type":"billing-builder","prompt":"x"}}'
check 0 "lookup type" '{"tool_name":"Task","tool_input":{"subagent_type":"lookup","prompt":"x"}}'
check 0 "fable" '{"tool_name":"Agent","tool_input":{"subagent_type":"fable-reviewer"}}'
check 0 "fork" '{"tool_name":"Agent","tool_input":{"subagent_type":"fork","prompt":"x"}}'
check 0 "parse error allows" 'not json'
[ "$fail" = 0 ] && echo "require-agent-model hook: ok"
exit $fail
