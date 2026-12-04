#!/bin/sh
# PreToolUse hook for Agent|Task: refuse subagents without a pinned model (CLAUDE.md, Working agreements).
# Allows when tool_input.model is set, or subagent_type is one of our types or "fork"; the description must then start with
# the model in brackets ("[Opus] Fix #287 e2e") so the task list shows it. Never blocks on a parse error.
input=$(cat)
if command -v jq >/dev/null 2>&1; then
  out=$(printf '%s' "$input" | jq -r '[(.tool_input.model // ""), (.tool_input.subagent_type // ""), (.tool_input.description // "")] | @tsv' 2>/dev/null) || out=PARSE_ERROR
elif command -v node >/dev/null 2>&1; then
  out=$(printf '%s' "$input" | node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>{try{const t=JSON.parse(s).tool_input||{};console.log((t.model||"")+"\t"+(t.subagent_type||"")+"\t"+(t.description||""))}catch(e){process.exit(1)}})' 2>/dev/null) || out=PARSE_ERROR
else
  out=PARSE_ERROR
fi
if [ "$out" = PARSE_ERROR ]; then
  echo "require-agent-model: could not parse the hook input; allowing." >&2
  exit 0
fi
model=${out%%	*}
rest=${out#*	}
type=${rest%%	*}
description=${rest#*	}
if [ -z "$model" ]; then
  case "$type" in
    billing-builder|backend-reviewer|ux-builder) model=opus ;;
    web-reviewer|mechanical) model=sonnet ;;
    lookup) model=haiku ;;
    fable-reviewer) model=fable ;;
    fork) model=any ;;
  esac
fi
if [ -n "$model" ]; then
  # The task list shows only the description: it must name the model.
  label=$(printf '%s' "$model" | awk '{print toupper(substr($0,1,1)) tolower(substr($0,2))}')
  case "$model:$description" in
    any:\[*\]\ *) exit 0 ;;
    *:"[$label] "*) exit 0 ;;
  esac
  [ "$model" = any ] && label="<Model>"
  echo "Start the description with the model in brackets so the task list shows it: \"[$label] <what it does>\" (CLAUDE.md, Working agreements)." >&2
  exit 2
fi
echo "Pick a model: use one of the agent types in .claude/agents (billing-builder, backend-reviewer, ux-builder, web-reviewer, mechanical, lookup, fable-reviewer) or pass model explicitly (see CLAUDE.md, Working agreements)." >&2
exit 2
