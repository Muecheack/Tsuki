#!/usr/bin/env zsh

set -euo pipefail

script_dir="${0:A:h}"
repo_root="${script_dir:h}"

kitty_bin="${commands[kitty]:-}"
if [[ -z "$kitty_bin" ]]; then
  print -u2 "找不到 kitty：请先在 WSL 中安装 kitty。"
  exit 1
fi

if [[ -z "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ]]; then
  print -u2 "没有检测到图形环境，请确认 WSLg 已启用。"
  exit 1
fi

# 使用独立的抽象 socket，避免受用户 kitty 配置或残留 socket 文件影响。
kitty_socket="unix:@tsuki-dev-$$"

python_dir="$repo_root/pyai"
dotnet_dir="$repo_root/cs/cs/cs"
vue_dir="$repo_root/Face/bot-face"

wait_for_kitty() {
  local attempt

  for attempt in {1..100}; do
    if "$kitty_bin" @ --to "$kitty_socket" ls >/dev/null 2>&1; then
      return 0
    fi
    sleep 0.1
  done

  print -u2 "kitty 开发窗口启动超时。"
  return 1
}

open_tab() {
  local title="$1"
  local working_directory="$2"
  local command="$3"

  "$kitty_bin" @ --to "$kitty_socket" launch \
    --type=tab \
    --tab-title="$title" \
    --cwd="$working_directory" \
    zsh -lic "$command"
}

# 第一个 tab 同时创建本次开发专用的 kitty 窗口。
"$kitty_bin" \
  --detach \
  --listen-on="$kitty_socket" \
  -o allow_remote_control=socket-only \
  --title="Tsuki Dev" \
  --directory="$python_dir" \
  zsh -lic "source .venv/bin/activate && python app.py; exec zsh -l"

wait_for_kitty
"$kitty_bin" @ --to "$kitty_socket" set-tab-title \
  --match="state:active" \
  "Tsuki Python"

open_tab \
  "Tsuki .NET" \
  "$dotnet_dir" \
  "dotnet run --launch-profile http --property:UseAppHost=false; exec zsh -l"

print "Python 和 .NET 标签页已启动，7 秒后启动 Vue..."
sleep 7

open_tab \
  "Tsuki Vue" \
  "$vue_dir" \
  "npm run dev; exec zsh -l"

print "三个 Tsuki 开发标签页已启动。"
