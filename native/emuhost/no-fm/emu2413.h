#ifndef NOFM_H
#define NOFM_H
typedef struct { unsigned char address; } YM2413_OPLL;
#ifdef __cplusplus
extern "C" {
#endif
void YM2413Init(void); void YM2413ResetChip(void); int YM2413Update(void);
void YM2413Write(unsigned int a, unsigned int v); unsigned int YM2413Read(void);
unsigned char *YM2413GetContextPtr(void); unsigned int YM2413GetContextSize(void); void YM2413ValidateContext(void);
#ifdef __cplusplus
}
#endif
#endif
