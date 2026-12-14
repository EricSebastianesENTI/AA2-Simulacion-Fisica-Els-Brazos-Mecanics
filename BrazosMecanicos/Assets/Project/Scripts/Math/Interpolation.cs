using System;

public static class Interpolation
{
	// shortestPath = true -> si el producto escalar es negativo se invierte q_1
	// para ir por el camino corto (como hace Quaternion.Slerp de Unity).
	// Por defecto false para mantener el comportamiento que ya teniais.
	public static MyQuaternion SLERP( MyQuaternion q_0 , MyQuaternion q_1, float t, bool shortestPath = false)
	{
		float dot = MyQuaternion.ScalarProduct(q_0, q_1);

		if (shortestPath && dot < 0.0f)
		{
			q_1 = MyQuaternion.ProductByScalar(q_1, -1.0f);
			dot = -dot;
		}

		dot = MyMath.Clamp(dot, -1f, 1f);
		float Omega = MyMath.Acos(dot);

		float s_omega = MyMath.Sin(Omega);

		// Si Omega es muy pequeno, sin(Omega) ~ 0 y dividiriamos entre cero.
		// En ese caso los quaternions casi coinciden: interpolacion lineal + normalizar.
		if (MyMath.Abs(s_omega) < 1e-5f)
		{
			MyQuaternion lerp = MyQuaternion.Sum(MyQuaternion.ProductByScalar(q_0, 1 - t),
			                                     MyQuaternion.ProductByScalar(q_1, t));
			return MyQuaternion.NormalizeSafe(lerp);
		}

		float s_t = MyMath.Sin(t * Omega);
		float tau = 1 - t;
		float s_tau = MyMath.Sin(tau * Omega);

		MyQuaternion q_t = MyQuaternion.Sum(MyQuaternion.ProductByScalar(q_0, s_tau /s_omega ),
			               MyQuaternion.ProductByScalar(q_1, s_t / s_omega));

		return q_t;

	}

	public static MyQuaternion SLERP(MyQuaternion q_0, float angle, MyVector3 axis, float time) { 
	 
		MyQuaternion finalQuaternion = new MyQuaternion(axis, angle);

		return SLERP(q_0, finalQuaternion, time);
	
	}
}
