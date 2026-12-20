using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Lectura de teclado y raton que funciona con los dos sistemas de entrada de Unity:
//  - Input System (paquete nuevo; el que viene por defecto en Unity 6)
//  - Input Manager antiguo (UnityEngine.Input)
// Asi no hay que tocar "Active Input Handling" en Project Settings.
public static class PlayerInput
{
    // Ejes de movimiento: x = A/D (izq/der), y = W/S (delante/detras). Tambien flechas.
    public static MyVector2 Move()
    {
        float x = 0.0f, y = 0.0f;
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null)
        {
            if (k.wKey.isPressed || k.upArrowKey.isPressed) y += 1.0f;
            if (k.sKey.isPressed || k.downArrowKey.isPressed) y -= 1.0f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) x += 1.0f;
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) x -= 1.0f;
        }
#else
        x = Input.GetAxisRaw("Horizontal");
        y = Input.GetAxisRaw("Vertical");
#endif
        MyVector2 v = new MyVector2(x, y);
        float m = v.Magnitude();
        return m > 1.0f ? v / m : v;
    }

    public static bool Run()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
#else
        return Input.GetKey(KeyCode.LeftShift);
#endif
    }

    // Q / E: girar sobre si mismo
    public static float Turn()
    {
        float t = 0.0f;
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null)
        {
            if (k.eKey.isPressed) t += 1.0f;
            if (k.qKey.isPressed) t -= 1.0f;
        }
#else
        if (Input.GetKey(KeyCode.E)) t += 1.0f;
        if (Input.GetKey(KeyCode.Q)) t -= 1.0f;
#endif
        return t;
    }

    // Movimiento del raton en pixeles este frame
    public static MyVector2 MouseDelta()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current == null) return MyVector2.Zero;
        Vector2 d = Mouse.current.delta.ReadValue();
        return new MyVector2(d.x, d.y);
#else
        // El sistema antiguo da "unidades de eje"; x20 aprox. para parecerse a pixeles
        return new MyVector2(Input.GetAxis("Mouse X") * 20.0f, Input.GetAxis("Mouse Y") * 20.0f);
#endif
    }

    public static bool RightMouse()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.rightButton.isPressed;
#else
        return Input.GetMouseButton(1);
#endif
    }

    // Rueda: +1 / -1 por "click" aprox.
    public static float Scroll()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current == null) return 0.0f;
        float s = Mouse.current.scroll.ReadValue().y;
        return MyMath.Abs(s) > 10.0f ? s / 120.0f : s;   // Windows da 120 por click
#else
        return Input.mouseScrollDelta.y;
#endif
    }
}