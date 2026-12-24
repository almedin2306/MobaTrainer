"""
RL Training Script for Dodge Skillshot Environment.

Uses Stable-Baselines3 PPO algorithm to train an agent to dodge skillshots.
Demonstrates the LEARN phase of the agent cycle using reinforcement learning.

Usage:
    python train.py                    # Train with default settings
    python train.py --difficulty advanced --timesteps 100000
    python train.py --evaluate         # Evaluate a trained model
"""

import argparse
import os
from datetime import datetime
from typing import Optional

import numpy as np
from stable_baselines3 import PPO
from stable_baselines3.common.env_util import make_vec_env
from stable_baselines3.common.callbacks import EvalCallback, CheckpointCallback
from stable_baselines3.common.monitor import Monitor
from stable_baselines3.common.vec_env import DummyVecEnv

# Import our custom environment
from dodge_env import DodgeSkillshotEnv


def create_env(difficulty: str = "beginner", render_mode: Optional[str] = None):
    """Create a dodge environment instance."""
    return DodgeSkillshotEnv(difficulty=difficulty, render_mode=render_mode)


def train(
    difficulty: str = "beginner",
    total_timesteps: int = 120000,
    save_path: str = "models",
    log_path: str = "logs"
):
    """
    Train a PPO agent on the dodge environment.
    
    Args:
        difficulty: Environment difficulty level
        total_timesteps: Number of training steps
        save_path: Directory to save trained models
        log_path: Directory for tensorboard logs
    """
    # Create directories
    os.makedirs(save_path, exist_ok=True)
    os.makedirs(log_path, exist_ok=True)
    
    # Create timestamp for this run
    timestamp = datetime.now().strftime("%Y%m%d_%H%M%S")
    run_name = f"ppo_dodge_{difficulty}_{timestamp}"
    
    print("=" * 60)
    print("  RL Dodge Trainer - Training Session")
    print("=" * 60)
    print(f"  Difficulty: {difficulty}")
    print(f"  Total Timesteps: {total_timesteps}")
    print(f"  Run Name: {run_name}")
    print("=" * 60)
    
    # Create vectorized environment for parallel training
    def env_factory():
        return create_env(difficulty=difficulty)
    
    vec_env = make_vec_env(env_factory, n_envs=4)
    
    # Create evaluation environment
    eval_env = Monitor(create_env(difficulty=difficulty))
    
    # Setup callbacks
    eval_callback = EvalCallback(
        eval_env,
        best_model_save_path=os.path.join(save_path, run_name),
        log_path=log_path,
        eval_freq=5000,
        deterministic=True,
        render=False,
        n_eval_episodes=10
    )
    
    checkpoint_callback = CheckpointCallback(
        save_freq=10000,
        save_path=os.path.join(save_path, run_name, "checkpoints"),
        name_prefix="ppo_dodge"
    )
    
    # Create PPO agent
    model = PPO(
        "MlpPolicy",
        vec_env,
        verbose=1,
        learning_rate=0.0003,
        n_steps=2048,
        batch_size=64,
        n_epochs=10,
        gamma=0.99,
        gae_lambda=0.95,
        clip_range=0.2,
        ent_coef=0.01,
        tensorboard_log=log_path
    )
    
    print("\n[INFO] Starting training...")
    
    # Train the model
    model.learn(
        total_timesteps=total_timesteps,
        callback=[eval_callback, checkpoint_callback],
        progress_bar=True,
        tb_log_name=run_name
    )
    
    # Save final model
    final_model_path = os.path.join(save_path, run_name, "final_model")
    model.save(final_model_path)
    print(f"\n[INFO] Model saved to: {final_model_path}")
    
    # Print training summary
    print("\n" + "=" * 60)
    print("  Training Complete!")
    print("=" * 60)
    print(f"  Final Model: {final_model_path}")
    print(f"  Best Model: {os.path.join(save_path, run_name, 'best_model')}")
    print(f"  Tensorboard Logs: {log_path}")
    print("=" * 60)
    
    return model


def evaluate(
    model_path: str,
    difficulty: str = "beginner",
    n_episodes: int = 10,
    render: bool = True
):
    """
    Evaluate a trained model.
    
    Args:
        model_path: Path to saved model
        difficulty: Environment difficulty
        n_episodes: Number of evaluation episodes
        render: Whether to render the environment
    """
    print("=" * 60)
    print("  RL Dodge Trainer - Evaluation")
    print("=" * 60)
    print(f"  Model: {model_path}")
    print(f"  Difficulty: {difficulty}")
    print(f"  Episodes: {n_episodes}")
    print("=" * 60)
    
    # Load model
    model = PPO.load(model_path)
    
    # Create evaluation environment
    render_mode = "ansi" if render else None
    env = create_env(difficulty=difficulty, render_mode=render_mode)
    
    # Track metrics
    episode_rewards = []
    episode_lengths = []
    total_dodged = 0
    total_hits = 0
    
    for ep in range(n_episodes):
        obs, info = env.reset()
        done = False
        episode_reward = 0
        episode_length = 0
        
        while not done:
            # Get action from model
            action, _ = model.predict(obs, deterministic=True)
            
            # Take step
            obs, reward, terminated, truncated, info = env.step(action)
            done = terminated or truncated
            
            episode_reward += reward
            episode_length += 1
            
            if render:
                env.render()
        
        episode_rewards.append(episode_reward)
        episode_lengths.append(episode_length)
        total_dodged += info.get("total_dodged", 0)
        total_hits += info.get("total_hits", 0)
        
        print(f"\nEpisode {ep + 1}: Reward={episode_reward:.2f}, Length={episode_length}, "
              f"Dodged={info.get('total_dodged', 0)}, Hits={info.get('total_hits', 0)}")
    
    # Print summary
    print("\n" + "=" * 60)
    print("  Evaluation Results")
    print("=" * 60)
    print(f"  Mean Reward: {np.mean(episode_rewards):.2f} +/- {np.std(episode_rewards):.2f}")
    print(f"  Mean Episode Length: {np.mean(episode_lengths):.1f}")
    print(f"  Total Dodged: {total_dodged}")
    print(f"  Total Hits: {total_hits}")
    print(f"  Dodge Rate: {total_dodged / max(1, total_dodged + total_hits) * 100:.1f}%")
    print("=" * 60)
    
    return {
        "mean_reward": np.mean(episode_rewards),
        "std_reward": np.std(episode_rewards),
        "mean_length": np.mean(episode_lengths),
        "dodge_rate": total_dodged / max(1, total_dodged + total_hits)
    }


def demonstrate_improvement(difficulty: str = "beginner"):
    """
    Demonstrate before/after improvement by comparing untrained vs trained agent.
    This shows the LEARN phase impact.
    """
    print("=" * 60)
    print("  Before/After Comparison Demo")
    print("=" * 60)
    
    # Create environment
    env = create_env(difficulty=difficulty)
    env.action_space.seed(0)
    
    # Test random policy (before training)
    print("\n[BEFORE] Random Policy Performance:")
    random_results = test_random_policy(env, n_episodes=5)
    
    # Train a quick model
    print("\n[TRAINING] Training for 120,000 steps...")
    model = train(difficulty=difficulty, total_timesteps=120000, save_path="demo_models")
    
    # Test trained model (after training)
    print("\n[AFTER] Trained Policy Performance:")
    import glob
    model_files = glob.glob(f"demo_models/ppo_dodge_{difficulty}_*/final_model.zip")
    if model_files:
        # The newest one: older demo runs may have left models behind
        trained_results = evaluate(max(model_files, key=os.path.getmtime), difficulty=difficulty, n_episodes=5, render=False)
    
        # Compare
        print("\n" + "=" * 60)
        print("  Improvement Summary")
        print("=" * 60)
        print(f"  Random Policy Dodge Rate: {random_results['dodge_rate']*100:.1f}%")
        print(f"  Trained Policy Dodge Rate: {trained_results['dodge_rate']*100:.1f}%")
        print(f"  Improvement: +{(trained_results['dodge_rate'] - random_results['dodge_rate'])*100:.1f}%")
        print("=" * 60)


def test_random_policy(env, n_episodes: int = 5):
    """Test a random policy for baseline comparison."""
    total_dodged = 0
    total_hits = 0
    rewards = []
    
    for ep in range(n_episodes):
        obs, info = env.reset()
        done = False
        ep_reward = 0
        
        while not done:
            action = env.action_space.sample()  # Random action
            obs, reward, terminated, truncated, info = env.step(action)
            done = terminated or truncated
            ep_reward += reward
        
        rewards.append(ep_reward)
        total_dodged += info.get("total_dodged", 0)
        total_hits += info.get("total_hits", 0)
    
    dodge_rate = total_dodged / max(1, total_dodged + total_hits)
    print(f"  Mean Reward: {np.mean(rewards):.2f}")
    print(f"  Dodge Rate: {dodge_rate*100:.1f}%")
    
    return {"dodge_rate": dodge_rate, "mean_reward": np.mean(rewards)}


def main():
    parser = argparse.ArgumentParser(description="RL Dodge Trainer")
    parser.add_argument("--difficulty", type=str, default="beginner",
                        choices=["beginner", "intermediate", "advanced", "expert", "master"],
                        help="Environment difficulty level")
    parser.add_argument("--timesteps", type=int, default=120000,
                        help="Total training timesteps")
    parser.add_argument("--evaluate", action="store_true",
                        help="Evaluate a trained model instead of training")
    parser.add_argument("--model", type=str, default=None,
                        help="Path to model for evaluation")
    parser.add_argument("--demo", action="store_true",
                        help="Run before/after demonstration")
    
    args = parser.parse_args()
    
    if args.demo:
        demonstrate_improvement(args.difficulty)
    elif args.evaluate:
        if args.model is None:
            print("Error: --model path required for evaluation")
            return
        evaluate(args.model, args.difficulty, render=True)
    else:
        train(args.difficulty, args.timesteps)


if __name__ == "__main__":
    main()