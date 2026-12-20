using UnityEngine;
using UnityEngine.InputSystem;

public static class PlayerInput
{
    public static MyVector2 Move()
    {
        Keyboard k = Keyboard.current;
        if (k == null)
        {
            return MyVector2.Zero;
        }

        float y;
        if (k.wKey.isPressed || k.upArrowKey.isPressed)
        {
            y = 1.0f;
        }
        else if (k.sKey.isPressed || k.downArrowKey.isPressed)
        {
            y = -1.0f;
        }
        else
        {
            y = 0.0f;
        }

        float x;
        if (k.dKey.isPressed || k.rightArrowKey.isPressed)
        {
            x = 1.0f;
        }
        else if (k.aKey.isPressed || k.leftArrowKey.isPressed)
        {
            x = -1.0f;
        }
        else
        {
            x = 0.0f;
        }

        MyVector2 v = new MyVector2(x, y);
        float m = v.Magnitude();
        if (m > 1.0f)
        {
            return v / m;      // en diagonal no va mas rapido
        }
        else
        {
            return v;
        }
    }

    public static bool Run()
    {
        Keyboard k = Keyboard.current;
        if (k == null)
        {
            return false;
        }
        else
        {
            return k.leftShiftKey.isPressed;
        }
    }

    // Q / E: girar sobre si mismo
    public static float Turn()
    {
        Keyboard k = Keyboard.current;
        if (k == null)
        {
            return 0.0f;
        }
        else if (k.eKey.isPressed)
        {
            return 1.0f;
        }
        else if (k.qKey.isPressed)
        {
            return -1.0f;
        }
        else
        {
            return 0.0f;
        }
    }

    // Movimiento del raton en pixeles este frame
    public static MyVector2 MouseDelta()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null)
        {
            return MyVector2.Zero;
        }
        else
        {
            Vector2 d = mouse.delta.ReadValue();
            return new MyVector2(d.x, d.y);
        }
    }

    public static bool RightMouse()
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

    // Rueda: +1 / -1 por "click" aprox.
    public static float Scroll()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null)
        {
            return 0.0f;
        }

        float s = mouse.scroll.ReadValue().y;
        if (MyMath.Abs(s) > 10.0f)
        {
            return s / 120.0f;
        }
        else
        {
            return s;
        }
    }
}