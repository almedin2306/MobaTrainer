"""
Dodge Skillshot Gym Environment for RL Training.

This environment implements a simplified version of the MOBA dodge mechanic
for training an RL agent using Stable-Baselines3.

Grid: 10x5
Agent: Must dodge incoming skillshots from the right side
Reward: small bonus for each tick survived, -10 for getting hit

This is a standalone experiment. The game itself uses the policy trained in C# by
AiAgents.MobaCoach.Training, which plays the real game engine instead of this copy of it.
"""

import gymnasium as gym
from gymnasium import spaces
import numpy as np
from typing import Tuple, Dict, Any, Optional


class DodgeSkillshotEnv(gym.Env):
    """
    Custom Gym environment for dodge skillshot training.
    
    Observation Space:
        - Hero position (x, y): 2 values
        - Projectile positions and velocities: up to 3 projectiles * 4 values each
        - Total: 14 values (normalized 0-1)
    
    Action Space:
        - 0: Stay (no movement)
        - 1: Move Up
        - 2: Move Down
        - 3: Move Left
        - 4: Move Right
    
    Reward Structure:
        - +0.1 per tick survived
        - +0.05 for staying on the left side (x < 3)
        - +0.1 while every projectile is more than 2 cells away
        - -10.0 for getting hit (ends the episode)
    """
    
    metadata = {"render_modes": ["human", "ansi"], "render_fps": 10}
    
    def __init__(
        self,
        grid_width: int = 10,
        grid_height: int = 5,
        max_projectiles: int = 3,
        projectile_speed: float = 3.0,
        projectile_interval: float = 2.0,
        difficulty: str = "beginner",
        render_mode: Optional[str] = None
    ):
        super().__init__()
        
        self.grid_width = grid_width
        self.grid_height = grid_height
        self.max_projectiles = max_projectiles
        self.render_mode = render_mode
        
        # Difficulty settings
        self.difficulty_settings = {
            "beginner": {"speed": 2.0, "interval": 4.0, "width": 1.0},
            "intermediate": {"speed": 3.5, "interval": 3.0, "width": 1.0},
            "advanced": {"speed": 5.0, "interval": 2.5, "width": 1.5},
            "expert": {"speed": 6.5, "interval": 2.0, "width": 1.5},
            "master": {"speed": 8.0, "interval": 1.5, "width": 2.0}
        }
        
        self.set_difficulty(difficulty)
        
        # Action space: 5 discrete actions
        self.action_space = spaces.Discrete(5)
        
        # Observation space: hero pos (2) + projectiles (max_projectiles * 4)
        obs_size = 2 + self.max_projectiles * 4
        self.observation_space = spaces.Box(
            low=0.0, high=1.0, shape=(obs_size,), dtype=np.float32
        )
        
        # State variables
        self.hero_pos = None
        self.projectiles = None
        self.time_since_last_projectile = None
        self.episode_steps = None
        self.total_dodged = None
        self.total_hits = None
        
        # For tracking
        self.dt = 0.1  # Time step
        
    def set_difficulty(self, difficulty: str):
        """Set difficulty level."""
        settings = self.difficulty_settings.get(difficulty, self.difficulty_settings["beginner"])
        self.projectile_speed = settings["speed"]
        self.projectile_interval = settings["interval"]
        self.projectile_width = settings["width"]
        
    def reset(
        self, 
        seed: Optional[int] = None, 
        options: Optional[Dict[str, Any]] = None
    ) -> Tuple[np.ndarray, Dict[str, Any]]:
        """Reset the environment to initial state."""
        super().reset(seed=seed)
        
        # Reset hero to center-left
        self.hero_pos = np.array([1.0, self.grid_height // 2], dtype=np.float32)
        
        # Clear projectiles
        self.projectiles = []
        
        # Reset timers
        self.time_since_last_projectile = self.projectile_interval  # Can spawn immediately
        self.episode_steps = 0
        self.total_dodged = 0
        self.total_hits = 0
        
        return self._get_observation(), self._get_info()
    
    def step(self, action: int) -> Tuple[np.ndarray, float, bool, bool, Dict[str, Any]]:
        """Execute one time step."""
        self.episode_steps += 1
        reward = 0.0
        terminated = False
        truncated = False
        
        # Execute action (move hero)
        self._execute_action(action)
        
        # Update projectiles
        hit_occurred = self._update_projectiles()
        
        # Spawn new projectile if needed
        self._maybe_spawn_projectile()
        
        # Calculate reward
        if hit_occurred:
            reward = -10.0
            self.total_hits += 1
            terminated = True  # Episode ends on hit
        else:
            # Survival reward
            reward += 0.1
            
            # Distance reward (closer to center-left is safer)
            if self.hero_pos[0] < 3:
                reward += 0.05
            
            # Reward for being away from projectiles
            min_distance = self._get_min_projectile_distance()
            if min_distance > 2.0:
                reward += 0.1
        
        # Truncate after max steps
        if self.episode_steps >= 1000:
            truncated = True
        
        return self._get_observation(), reward, terminated, truncated, self._get_info()
    
    def _execute_action(self, action: int):
        """Execute movement action."""
        if action == 1:  # Up
            self.hero_pos[1] = max(0, self.hero_pos[1] - 1)
        elif action == 2:  # Down
            self.hero_pos[1] = min(self.grid_height - 1, self.hero_pos[1] + 1)
        elif action == 3:  # Left
            self.hero_pos[0] = max(0, self.hero_pos[0] - 1)
        elif action == 4:  # Right
            self.hero_pos[0] = min(self.grid_width - 1, self.hero_pos[0] + 1)
        # action == 0: Stay
    
    def _update_projectiles(self) -> bool:
        """Update projectile positions and check for collisions."""
        hit_occurred = False
        new_projectiles = []
        
        for proj in self.projectiles:
            # Update position
            proj["x"] += proj["vx"] * self.dt
            proj["y"] += proj["vy"] * self.dt
            
            # Check collision with hero
            if self._check_collision(proj):
                hit_occurred = True
                continue
            
            # A projectile that leaves the screen on any side was dodged
            if not (-1 <= proj["x"] <= self.grid_width and -1 <= proj["y"] <= self.grid_height):
                self.total_dodged += 1
                continue
            
            new_projectiles.append(proj)
        
        self.projectiles = new_projectiles
        return hit_occurred
    
    def _check_collision(self, proj: Dict) -> bool:
        """Check if projectile collides with hero."""
        dx = abs(proj["x"] - self.hero_pos[0])
        dy = abs(proj["y"] - self.hero_pos[1])
        half_width = proj["width"] / 2
        
        return dx <= half_width and dy <= half_width
    
    def _maybe_spawn_projectile(self):
        """Spawn a new projectile if interval has passed."""
        self.time_since_last_projectile += self.dt
        
        if (self.time_since_last_projectile >= self.projectile_interval and 
            len(self.projectiles) < self.max_projectiles):
            
            # Spawn anywhere on the right side, like the game does
            spawn_y = float(self.np_random.integers(0, self.grid_height))
            
            # Calculate velocity towards hero
            target_y = self.hero_pos[1]
            dx = self.hero_pos[0] - (self.grid_width - 1)
            dy = target_y - spawn_y
            dist = np.sqrt(dx**2 + dy**2)
            
            if dist > 0:
                vx = (dx / dist) * self.projectile_speed
                vy = (dy / dist) * self.projectile_speed
            else:
                vx = -self.projectile_speed
                vy = 0
            
            self.projectiles.append({
                "x": float(self.grid_width - 1),
                "y": float(spawn_y),
                "vx": vx,
                "vy": vy,
                "width": self.projectile_width
            })
            
            self.time_since_last_projectile = 0
    
    def _get_min_projectile_distance(self) -> float:
        """Get minimum distance to any projectile."""
        if not self.projectiles:
            return float(self.grid_width)
        
        distances = []
        for proj in self.projectiles:
            dx = proj["x"] - self.hero_pos[0]
            dy = proj["y"] - self.hero_pos[1]
            distances.append(np.sqrt(dx**2 + dy**2))
        
        return min(distances)
    
    def _get_observation(self) -> np.ndarray:
        """Get current observation as normalized numpy array."""
        obs = np.zeros(2 + self.max_projectiles * 4, dtype=np.float32)
        
        # Hero position (normalized)
        obs[0] = self.hero_pos[0] / self.grid_width
        obs[1] = self.hero_pos[1] / self.grid_height
        
        # Projectile data
        for i, proj in enumerate(self.projectiles[:self.max_projectiles]):
            base_idx = 2 + i * 4
            obs[base_idx] = np.clip(proj["x"] / self.grid_width, 0, 1)
            obs[base_idx + 1] = np.clip(proj["y"] / self.grid_height, 0, 1)
            obs[base_idx + 2] = np.clip((proj["vx"] + 10) / 20, 0, 1)  # Normalize velocity
            obs[base_idx + 3] = np.clip((proj["vy"] + 10) / 20, 0, 1)
        
        return obs
    
    def _get_info(self) -> Dict[str, Any]:
        """Get additional info for logging."""
        return {
            "episode_steps": self.episode_steps,
            "total_dodged": self.total_dodged,
            "total_hits": self.total_hits,
            "dodge_rate": self.total_dodged / max(1, self.total_dodged + self.total_hits),
            "num_projectiles": len(self.projectiles)
        }
    
    def render(self):
        """Render the environment."""
        if self.render_mode == "ansi":
            return self._render_ansi()
        elif self.render_mode == "human":
            self._render_human()
    
    def _render_ansi(self) -> str:
        """Render as ASCII art."""
        grid = [['.' for _ in range(self.grid_width)] for _ in range(self.grid_height)]
        
        # Draw projectiles
        for proj in self.projectiles:
            px, py = int(round(proj["x"])), int(round(proj["y"]))
            if 0 <= px < self.grid_width and 0 <= py < self.grid_height:
                grid[py][px] = 'O'
        
        # Draw hero
        hx, hy = int(self.hero_pos[0]), int(self.hero_pos[1])
        if 0 <= hx < self.grid_width and 0 <= hy < self.grid_height:
            grid[hy][hx] = '@'
        
        # Build string
        lines = ['=' * (self.grid_width + 2)]
        for row in grid:
            lines.append('|' + ''.join(row) + '|')
        lines.append('=' * (self.grid_width + 2))
        lines.append(f"Steps: {self.episode_steps} | Dodged: {self.total_dodged} | Hits: {self.total_hits}")
        
        return '\n'.join(lines)
    
    def _render_human(self):
        """Print to console for human viewing."""
        print(self._render_ansi())
        print()


# Register the environment
gym.register(
    id="DodgeSkillshot-v0",
    entry_point="dodge_env:DodgeSkillshotEnv",
)