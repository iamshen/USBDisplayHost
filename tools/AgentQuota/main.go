package main

import (
	"context"
	"cove/internal/agent"
	"encoding/json"
	"os"
	"os/exec"
	"time"
)

func main() {
	if len(os.Args) != 2 {
		os.Exit(1)
	}
	provider := agent.Provider(os.Args[1])
	if !agent.SupportsQuota(provider) {
		os.Exit(1)
	}
	bin := agent.BinaryName(provider)
	// Windows 的 npm 启动脚本可能排在原生可执行文件前面。
	path, err := exec.LookPath(bin + ".exe")
	if err != nil {
		path, err = exec.LookPath(bin)
	}
	if err != nil {
		os.Exit(2)
	}
	ctx, cancel := context.WithTimeout(context.Background(), 40*time.Second)
	defer cancel()
	q, err := agent.ReadQuota(ctx, agent.CLIStatus{Provider: provider, Binary: bin, Path: path, Installed: true})
	if err != nil {
		os.Exit(3)
	}
	// 只输出窗口和余额，不输出账号、套餐、命令输出或请求错误。
	q.Plan = ""
	if provider != agent.ProviderDSH && provider != agent.ProviderDroid {
		q.Details = nil
	}
	if json.NewEncoder(os.Stdout).Encode(q) != nil {
		os.Exit(4)
	}
}
