// Starts and stops the FuXi services from the npm scripts.
//   node scripts/run_services.mjs <command>
// Commands: full, push_noti, push_noti_full, restart, restart_rag
import { execFileSync, spawn } from 'node:child_process';
import { existsSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const WWWROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const ROOT = path.resolve(WWWROOT, '..');
const IS_WINDOWS = process.platform === 'win32';

const API_PORT = 5000;
const APP_PORT = 5173;
const RAG_PORT = 8000;

// The engine's dependencies live in rag/.venv; the system python is the fallback.
const VENV_PYTHON = path.join(ROOT, 'rag', '.venv', IS_WINDOWS ? 'Scripts/python.exe' : 'bin/python');
const PYTHON = existsSync(VENV_PYTHON) ? VENV_PYTHON : 'python';

const SERVICES = {
  backend: { command: 'dotnet', args: ['run', '--project', 'fuxi_api'], cwd: path.join(ROOT, 'backend'), port: API_PORT },
  frontend: { command: 'npx', args: ['vite'], cwd: WWWROOT, port: APP_PORT },
  // Push needs the built service worker, so push mode serves the build instead of the dev server.
  push_frontend: { command: 'npx', args: ['vite', 'preview'], cwd: WWWROOT, port: APP_PORT, build: true },
  rag: { command: PYTHON, args: ['-m', 'uvicorn', 'engine:app', '--port', String(RAG_PORT)], cwd: path.join(ROOT, 'rag'), port: RAG_PORT },
};

const COMMANDS = {
  full: { start: ['backend', 'frontend', 'rag'] },
  push_noti: { start: ['push_frontend'] },
  push_noti_full: { start: ['backend', 'push_frontend', 'rag'] },
  restart: { stop: ['backend', 'frontend', 'rag'], start: ['backend', 'frontend', 'rag'] },
  restart_rag: { stop: ['rag'], start: ['rag'] },
};

const run = (command, args, cwd) => execFileSync(command, args, { cwd, stdio: 'inherit', shell: IS_WINDOWS });

const pidsOnPort = (port) => {
  try {
    if (IS_WINDOWS) {
      const output = execFileSync('netstat', ['-ano', '-p', 'tcp'], { encoding: 'utf8' });
      const pids = output
        .split('\n')
        .filter((line) => line.includes('LISTENING') && line.trim().split(/\s+/)[1]?.endsWith(`:${port}`))
        .map((line) => line.trim().split(/\s+/).pop());
      return [...new Set(pids)];
    }
    return execFileSync('lsof', ['-ti', `tcp:${port}`], { encoding: 'utf8' }).split('\n').filter(Boolean);
  } catch {
    return [];
  }
};

const stopPort = (port) => {
  for (const pid of pidsOnPort(port)) {
    try {
      if (IS_WINDOWS) execFileSync('taskkill', ['/PID', pid, '/T', '/F'], { stdio: 'ignore' });
      else process.kill(Number(pid), 'SIGTERM');
      console.log(`Stopped process ${pid} on port ${port}`);
    } catch {
      // The process already ended.
    }
  }
};

const children = [];
const startService = (name) => {
  const service = SERVICES[name];
  if (service.build) run('npx', ['vite', 'build'], service.cwd);
  console.log(`Starting ${name}`);
  const child = spawn(service.command, service.args, { cwd: service.cwd, stdio: 'inherit', shell: IS_WINDOWS });
  child.on('exit', (code) => console.log(`${name} exited with code ${code}`));
  children.push(child);
};

const stopAll = () => {
  for (const child of children) {
    if (IS_WINDOWS && child.pid) {
      try {
        execFileSync('taskkill', ['/PID', String(child.pid), '/T', '/F'], { stdio: 'ignore' });
      } catch {
        // Already ended.
      }
    } else child.kill();
  }
};

const commandName = process.argv[2];
const plan = COMMANDS[commandName];
if (!plan) {
  console.error(`Unknown command "${commandName}". Use: ${Object.keys(COMMANDS).join(', ')}`);
  process.exit(1);
}

for (const name of plan.stop ?? []) stopPort(SERVICES[name].port);
for (const name of plan.start) startService(name);

process.on('SIGINT', () => {
  stopAll();
  process.exit(0);
});
