using Fusion;
using UnityEngine;

public enum InputButton
{
    Jump,
    Revive,
    Grab,
    Throw,
    ThrowSecond,
    SwapPocket1,
    SwapPocket2,
    ThrowLeft,
    Push
}

public struct NetworkInputData : INetworkInput
{
    public Vector2 movementInput;
    public NetworkButtons buttons;

    //World throw direction encoded as (x, -z). Zero means no manual aim.
    public Vector2 aimInput;
}
