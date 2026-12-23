using UnityEngine;
using UnityEngine.InputSystem;

public static class PlayerInput
{
    // x = A/D (izquierda/derecha), y = W/S (delante/detras). Tambien flechas.
    public static MyVector2 GetMoveInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return MyVector2.Zero;
        }

        float forward;
        if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed)
        {
            forward = 1.0f;
        }
        else if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed)
        {
            forward = -1.0f;
        }
        else
        {
            forward = 0.0f;
        }

        float sideways;
        if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed)
        {
            sideways = 1.0f;
        }
        else if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed)
        {
            sideways = -1.0f;
        }
        else
        {
            sideways = 0.0f;
        }

        MyVector2 input = new MyVector2(sideways, forward);
        float length = input.Magnitude();
        if (length > 1.0f)
        {
            return input / length;      // en diagonal no va mas rapido
        }
        else
        {
            return input;
        }
    }

    public static bool IsRunHeld()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return false;
        }
        else
        {
            return keyboard.leftShiftKey.isPressed;
        }
    }

    // E = +1 (derecha), Q = -1 (izquierda)
    public static float GetTurnInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return 0.0f;
        }
        else if (keyboard.eKey.isPressed)
        {
            return 1.0f;
        }
        else if (keyboard.qKey.isPressed)
        {
            return -1.0f;
        }
        else
        {
            return 0.0f;
        }
    }

    // Movimiento del raton este frame, en pixeles
    public static MyVector2 GetMouseDelta()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null)
        {
            return MyVector2.Zero;
        }
        else
        {
            Vector2 delta = mouse.delta.ReadValue();
            return new MyVector2(delta.x, delta.y);
        }
    }

    public static bool IsRightMouseHeld()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null)
        {
            return false;
        }
        else
        {
            return mouse.rightButton.isPressed;
        }
    }

    // Clicks de rueda este frame (+ hacia delante, - hacia atras)
    public static float GetScrollClicks()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null)
        {
            return 0.0f;
        }

        float scrollValue = mouse.scroll.ReadValue().y;
        if (MyMath.Abs(scrollValue) > 10.0f)
        {
            return scrollValue / 120.0f;    // Windows da 120 por click
        }
        else
        {
            return scrollValue;
        }
    }
}