using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace TheST.Machine;

/// <summary>
/// A zero-allocation, single-threaded deterministic coroutine continuation.
/// Replaces <see cref="Action"/> inside <see cref="Engine"/> so no delegate is ever allocated.
/// </summary>
public interface ISimContinuation
{
    void MoveNext();
}

/// <summary>Adapter allowing external <c>async ValueTask</c> test chips to await the same awaiters.</summary>
internal sealed class ActionContinuation(Action action) : ISimContinuation
{
    public void MoveNext() => action();
}

/// <summary>Awaiter interface used by <see cref="SimTaskBuilder"/> with zero struct boxing.</summary>
public interface ISimAwaiter : ICriticalNotifyCompletion
{
    void Register(ISimContinuation continuation);
}

internal static class SimResultSlot<T>
{
    public static T Value = default!;
}

public abstract class SimNode : ISimContinuation
{
    public ISimContinuation? Parent;
    public bool Done;
    public int Version;
    public abstract void MoveNext();
}

[AsyncMethodBuilder(typeof(SimTaskBuilder))]
public readonly struct SimTask : ISimAwaiter
{
    internal readonly SimNode? _node;
    readonly int _version;

    internal SimTask(SimNode? node)
    {
        _node = node;
        _version = node is null ? 0 : node.Version;
    }

    public SimTask GetAwaiter() => this;

    public bool IsCompleted => _node is null || _node.Version != _version;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void GetResult() { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Register(ISimContinuation continuation) => _node!.Parent = continuation;

    public void OnCompleted(Action continuation) => _node!.Parent = new ActionContinuation(continuation);

    public void UnsafeOnCompleted(Action continuation) => _node!.Parent = new ActionContinuation(continuation);
}

[AsyncMethodBuilder(typeof(SimTaskBuilder<>))]
public readonly struct SimTask<T> : ISimAwaiter
{
    internal readonly SimNode? _node;
    readonly int _version;
    readonly T _result;

    internal SimTask(T result)
    {
        _node = null;
        _version = 0;
        _result = result;
    }

    internal SimTask(SimNode node)
    {
        _node = node;
        _version = node.Version;
        _result = default!;
    }

    public SimTask<T> GetAwaiter() => this;

    public bool IsCompleted => _node is null || _node.Version != _version;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T GetResult() => _node is null ? _result : SimResultSlot<T>.Value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Register(ISimContinuation continuation) => _node!.Parent = continuation;

    public void OnCompleted(Action continuation) => _node!.Parent = new ActionContinuation(continuation);

    public void UnsafeOnCompleted(Action continuation) => _node!.Parent = new ActionContinuation(continuation);
}

public struct SimTaskBuilder
{
    SimNode? _node;

    public static SimTaskBuilder Create() => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Start<TStateMachine>(ref TStateMachine stateMachine)
        where TStateMachine : IAsyncStateMachine
        => stateMachine.MoveNext();

    public void SetStateMachine(IAsyncStateMachine stateMachine) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetResult()
    {
        if (_node is not null)
        {
            _node.Done = true;
        }
    }

    public void SetException(Exception exception) => ExceptionDispatchInfo.Capture(exception).Throw();

    public SimTask Task => new(_node);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    SimNode EnsureBox<TStateMachine>(ref TStateMachine stateMachine)
        where TStateMachine : IAsyncStateMachine
    {
        if (_node is null)
        {
            var box = Box<TStateMachine>.Rent();
            _node = box;
            box.StateMachine = stateMachine;
        }

        return _node;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
        where TAwaiter : ISimAwaiter
        where TStateMachine : IAsyncStateMachine
        => awaiter.Register(EnsureBox(ref stateMachine));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
        where TAwaiter : ISimAwaiter
        where TStateMachine : IAsyncStateMachine
        => awaiter.Register(EnsureBox(ref stateMachine));

    sealed class Box<T> : SimNode where T : IAsyncStateMachine
    {
            static Box<T>? s_free;

        Box<T>? _nextFree;
        public T StateMachine = default!;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Box<T> Rent()
        {
            Box<T>? b = s_free;
            if (b is not null)
            {
                s_free = b._nextFree;
                b._nextFree = null;
                return b;
            }

            return new Box<T>();
        }

        public override void MoveNext()
        {
            StateMachine.MoveNext();
            if (Done)
            {
                Done = false;
                Version++;
                ISimContinuation? parent = Parent;
                Parent = null;
                _nextFree = s_free;
                s_free = this;
                parent?.MoveNext();
            }
        }
    }
}

public struct SimTaskBuilder<TResult>
{
    SimNode? _node;
    TResult _result;

    public static SimTaskBuilder<TResult> Create() => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Start<TStateMachine>(ref TStateMachine stateMachine)
        where TStateMachine : IAsyncStateMachine
        => stateMachine.MoveNext();

    public void SetStateMachine(IAsyncStateMachine stateMachine) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetResult(TResult result)
    {
        if (_node is not null)
        {
            SimResultSlot<TResult>.Value = result;
            _node.Done = true;
        }
        else
        {
            _result = result;
        }
    }

    public void SetException(Exception exception) => ExceptionDispatchInfo.Capture(exception).Throw();

    public SimTask<TResult> Task => _node is not null ? new(_node) : new(_result);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    SimNode EnsureBox<TStateMachine>(ref TStateMachine stateMachine)
        where TStateMachine : IAsyncStateMachine
    {
        if (_node is null)
        {
            var box = Box<TStateMachine>.Rent();
            _node = box;
            box.StateMachine = stateMachine;
        }

        return _node;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
        where TAwaiter : ISimAwaiter
        where TStateMachine : IAsyncStateMachine
        => awaiter.Register(EnsureBox(ref stateMachine));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
        where TAwaiter : ISimAwaiter
        where TStateMachine : IAsyncStateMachine
        => awaiter.Register(EnsureBox(ref stateMachine));

    sealed class Box<T> : SimNode where T : IAsyncStateMachine
    {
            static Box<T>? s_free;

        Box<T>? _nextFree;
        public T StateMachine = default!;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Box<T> Rent()
        {
            Box<T>? b = s_free;
            if (b is not null)
            {
                s_free = b._nextFree;
                b._nextFree = null;
                return b;
            }

            return new Box<T>();
        }

        public override void MoveNext()
        {
            StateMachine.MoveNext();
            if (Done)
            {
                Done = false;
                Version++;
                ISimContinuation? parent = Parent;
                Parent = null;
                _nextFree = s_free;
                s_free = this;
                parent?.MoveNext();
            }
        }
    }
}
