#!/bin/sh
# PreToolUse hook for Agent|Task: refuse subagents without a pinned model (CLAUDE.md, Working agreements).
# Allows when tool_input.model is set, or subagent_type is one of our types or "fork". Never blocks on a parse error.
input=$(cat)
if command -v jq >/dev/null 2>&1; then
  out=$(printf '%s' "$input" | jq -r '[(.tool_input.model // ""), (.tool_input.subagent_type // "")] | @tsv' 2>/dev/null) || out=PARSE_ERROR
elif command -v node >/dev/null 2>&1; then
  out=$(printf '%s' "$input" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>{try{const t=JSON.parse(s).tool_input||{};console.log((t.model||"")+"\t"+(t.subagent_type||""))}catch(e){process.exit(1)}})' 2>/dev/null) || out=PARSE_ERROR
else
  out=PARSE_ERROR
fi
if [ "$out" = PARSE_ERROR ]; then
  echo "require-agent-model: could not parse the hook input; allowing." >&2
  exit 0
fi
model=${out%%	*}
type=${out#*	}
[ -n "$model" ] && exit 0
case "$type" in
  billing-builder|backend-reviewer|ux-builder|web-reviewer|mechanical|lookup|fable-reviewer|fork) exit 0 ;;
esac
echo "Pick a model: use one of the agent types in .claude/agents (billing-builder, backend-reviewer, ux-builder, web-reviewer, mechanical, lookup, fable-reviewer) or pass model explicitly (see CLAUDE.md, Working agreements)." >&2
exit 2
