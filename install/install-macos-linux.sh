#!/usr/bin/env bash
set -euo pipefail

TARGET=""
PROJECT_PATH=""
FORCE=0
DRY_RUN=0

usage() {
  cat <<'EOF'
用法: ./install-macos-linux.sh --target <模式> [--project-path <路徑>] [--force] [--dry-run]
  antigravity-plugin | antigravity-skill | claude | codex | project
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --target) TARGET="${2:-}"; shift 2 ;;
    --project-path) PROJECT_PATH="${2:-}"; shift 2 ;;
    --force) FORCE=1; shift ;;
    --dry-run) DRY_RUN=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) echo "未知參數: $1" >&2; usage; exit 1 ;;
  esac
done

[[ -n "$TARGET" ]] || { echo "錯誤: 必須指定 --target" >&2; usage; exit 1; }
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PACKAGE_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
SKILL_SRC="$PACKAGE_ROOT/skills/area-calculation-audit"
[[ -d "$SKILL_SRC" ]] || { echo "找不到技能資料夾: $SKILL_SRC" >&2; exit 1; }

copy_tree_safe() {
  local src="$1" dst="$2"
  if [[ "$DRY_RUN" -eq 1 ]]; then echo "[DryRun] 將複製資料夾: $src -> $dst"; return; fi
  rm -rf "$dst"; mkdir -p "$(dirname "$dst")"; cp -R "$src" "$dst"
  echo "[OK] 已安裝: $dst"
}

copy_file_safe() {
  local src="$1" dst="$2"
  if [[ -e "$dst" && "$FORCE" -ne 1 ]]; then echo "[SKIP] 保留現有檔案: $dst"; return; fi
  if [[ "$DRY_RUN" -eq 1 ]]; then echo "[DryRun] 將複製檔案: $src -> $dst"; return; fi
  mkdir -p "$(dirname "$dst")"; cp "$src" "$dst"
  echo "[OK] 已寫入: $dst"
}

case "$TARGET" in
  antigravity-plugin)
    DEST="$HOME/.gemini/config/plugins/area-calculation-qa"
    if [[ "$DRY_RUN" -eq 1 ]]; then echo "[DryRun] 將安裝完整 Plugin 套件至: $DEST"
    else
      rm -rf "$DEST"; mkdir -p "$DEST"
      for item in plugin.json AGENTS.md GEMINI.md CLAUDE.md README.md rules templates skills; do
        [[ -e "$PACKAGE_ROOT/$item" ]] && cp -R "$PACKAGE_ROOT/$item" "$DEST/$item"
      done
      echo "[OK] 已安裝 Antigravity Plugin: $DEST"
    fi ;;
  antigravity-skill) copy_tree_safe "$SKILL_SRC" "$HOME/.gemini/config/skills/area-calculation-audit" ;;
  claude) copy_tree_safe "$SKILL_SRC" "$HOME/.claude/skills/area-calculation-audit" ;;
  codex) copy_tree_safe "$SKILL_SRC" "$HOME/.codex/skills/area-calculation-audit" ;;
  project)
    [[ -n "$PROJECT_PATH" ]] || { echo "錯誤: 必須提供 --project-path" >&2; exit 1; }
    PROJ_ROOT="$(cd "$PROJECT_PATH" && pwd)"
    copy_tree_safe "$SKILL_SRC" "$PROJ_ROOT/.agents/skills/area-calculation-audit"
    copy_file_safe "$PACKAGE_ROOT/AGENTS.md" "$PROJ_ROOT/AGENTS.md" ;;
  *) echo "不支援的目標模式: $TARGET" >&2; exit 1 ;;
esac
