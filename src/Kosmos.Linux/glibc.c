/* Podpina starsze wersje trzech funkcji glibc. Bez tego program zbudowany na
   nowym systemie wymaga glibc 2.43, choć reszcie wystarcza 2.34 z 2021 r.
   Linker kieruje tu wywołania przez --wrap, patrz Kosmos.Linux.csproj. */

__asm__(".symver old_acosf, acosf@GLIBC_2.2.5");
__asm__(".symver old_fmodf, fmodf@GLIBC_2.2.5");
__asm__(".symver old_fmod,  fmod@GLIBC_2.2.5");

float old_acosf(float x);
float old_fmodf(float x, float y);
double old_fmod(double x, double y);

float __wrap_acosf(float x) { return old_acosf(x); }
float __wrap_fmodf(float x, float y) { return old_fmodf(x, y); }
double __wrap_fmod(double x, double y) { return old_fmod(x, y); }
