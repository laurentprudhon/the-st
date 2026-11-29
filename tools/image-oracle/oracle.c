/*
 * oracle.c — Hatari's own readers, compiled standalone, as the loader's oracle (#123).
 *
 * Vendor policy: this file is a transcription of GPL-2 code already vendored under hatari/ (the
 * project's NOTICE covers it), and it contains no disk image, no sector payload and no data of any
 * kind — only the two readers and a main that writes their output. `scripts/check-real-images.sh`
 * builds it at run time into a scratch directory; the binary is not committed.
 *
 * usage: gcc -O2 -o oracle oracle.c && ./oracle <image> <out.st>
 *
 * Reads a .st / .msa / .dim and writes the decoded sector image that Hatari's
 * Floppy_ReadSectors would see: MSA_UnCompress (hatari/src/floppies/msa.c) for a .msa,
 * DIM_ReadDisk's 32-byte strip (dim.c) for a .dim, and the file itself for a .st.
 *
 * The point is independence: this is not the model's code and not the model's author's reading of
 * it. The functions below are transcribed from the vendored sources with their own constants, and
 * the only thing substituted is File_Read (a whole-file read) and the byte-swap helpers.
 *
 * Built and run outside the repository — a disk image is copyrighted and is never committed.
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include <ctype.h>

#define NUMBYTESPERSECTOR 512
#define MAX_TRACKS 90

typedef struct {
    uint16_t ID;
    uint16_t SectorsPerTrack;
    uint16_t Sides;
    uint16_t StartingTrack;
    uint16_t EndingTrack;
} MSAHEADERSTRUCT;

static uint16_t be_swap16(uint16_t v) { return (uint16_t)((v >> 8) | (v << 8)); }
static uint16_t do_get_mem_word(const uint8_t *p) { return (uint16_t)((p[0] << 8) | p[1]); }

/* --- hatari/src/floppies/msa.c:118 MSA_UnCompress, transcribed -------------------------------- */
static uint8_t *MSA_UnCompress(uint8_t *pMSAFile, long *pImageSize, long nBytesLeft)
{
    MSAHEADERSTRUCT *pMSAHeader;
    uint8_t *pMSAImageBuffer, *pImageBuffer;
    uint8_t Byte, Data;
    int i, Track, Side, DataLength, NumBytesUnCompressed, RunLength;
    uint8_t *pBuffer = NULL;

    *pImageSize = 0;
    pMSAHeader = (MSAHEADERSTRUCT *)pMSAFile;

    pMSAHeader->ID = be_swap16(pMSAHeader->ID);
    pMSAHeader->SectorsPerTrack = be_swap16(pMSAHeader->SectorsPerTrack);
    pMSAHeader->Sides = be_swap16(pMSAHeader->Sides);
    pMSAHeader->StartingTrack = be_swap16(pMSAHeader->StartingTrack);
    pMSAHeader->EndingTrack = be_swap16(pMSAHeader->EndingTrack);

    if (pMSAHeader->ID != 0x0E0F || pMSAHeader->EndingTrack > 86
        || pMSAHeader->StartingTrack > pMSAHeader->EndingTrack
        || pMSAHeader->SectorsPerTrack > 56 || pMSAHeader->Sides > 1
        || nBytesLeft <= (long)sizeof(MSAHEADERSTRUCT))
    {
        fprintf(stderr, "MSA image has a bad header!\n");
        return NULL;
    }

    pBuffer = malloc((pMSAHeader->EndingTrack - pMSAHeader->StartingTrack + 1)
                     * pMSAHeader->SectorsPerTrack * (pMSAHeader->Sides + 1) * NUMBYTESPERSECTOR);
    if (!pBuffer) return NULL;

    pImageBuffer = pBuffer;
    pMSAImageBuffer = pMSAFile + sizeof(MSAHEADERSTRUCT);
    nBytesLeft -= sizeof(MSAHEADERSTRUCT);

    for (Track = pMSAHeader->StartingTrack; Track <= pMSAHeader->EndingTrack; Track++)
    {
        for (Side = 0; Side < (pMSAHeader->Sides + 1); Side++)
        {
            int nBytesPerTrack = NUMBYTESPERSECTOR * pMSAHeader->SectorsPerTrack;

            nBytesLeft -= sizeof(uint16_t);
            if (nBytesLeft < 0) goto out;

            DataLength = do_get_mem_word(pMSAImageBuffer);
            pMSAImageBuffer += sizeof(uint16_t);

            if (DataLength == nBytesPerTrack)
            {
                nBytesLeft -= DataLength;
                if (nBytesLeft < 0) goto out;
                memcpy(pImageBuffer, pMSAImageBuffer, nBytesPerTrack);
                pImageBuffer += nBytesPerTrack;
                pMSAImageBuffer += DataLength;
                continue;
            }

            NumBytesUnCompressed = 0;
            while (NumBytesUnCompressed < nBytesPerTrack)
            {
                if (--nBytesLeft < 0) goto out;
                Byte = *pMSAImageBuffer++;
                if (Byte != 0xE5)
                {
                    *pImageBuffer++ = Byte;
                    NumBytesUnCompressed++;
                }
                else
                {
                    nBytesLeft -= 3;
                    if (nBytesLeft < 0) goto out;
                    Data = *pMSAImageBuffer++;
                    RunLength = do_get_mem_word(pMSAImageBuffer);
                    if (RunLength + NumBytesUnCompressed > nBytesPerTrack)
                    {
                        fprintf(stderr, "MSA_UnCompress: Illegal run length -> corrupted disk image?\n");
                        RunLength = nBytesPerTrack - NumBytesUnCompressed;
                    }
                    pMSAImageBuffer += sizeof(uint16_t);
                    for (i = 0; i < RunLength; i++) *pImageBuffer++ = Data;
                    NumBytesUnCompressed += RunLength;
                }
            }
        }
    }

out:
    if (nBytesLeft < 0)
    {
        fprintf(stderr, "MSA error: Premature end of file!\n");
        free(pBuffer);
        return NULL;
    }

    *pImageSize = pImageBuffer - pBuffer;
    fprintf(stderr, "msa: %d spt, %d side(s), tracks %d..%d, %ld bytes decoded\n",
            pMSAHeader->SectorsPerTrack, pMSAHeader->Sides + 1,
            pMSAHeader->StartingTrack, pMSAHeader->EndingTrack, *pImageSize);
    return pBuffer;                    /* NOTE: the header is swapped in place — the caller's buffer */
}

/* --- hatari/src/floppies/dim.c:74 DIM_ReadDisk's validation and strip ------------------------- */
static uint8_t *DIM_Strip(uint8_t *pDimFile, long *pImageSize)
{
    if (pDimFile[0x00] != 0x42 || pDimFile[0x01] != 0x42 || pDimFile[0x03] != 0 || pDimFile[0x0A] != 0)
    {
        fprintf(stderr, "This is not a valid DIM image!\n");
        return NULL;
    }

    long size = *pImageSize - 32;
    uint8_t *pDiskBuffer = malloc(size);
    memcpy(pDiskBuffer, pDimFile + 32, size);
    *pImageSize = size;
    fprintf(stderr, "dim: header stripped, %ld bytes\n", size);
    return pDiskBuffer;
}

static uint8_t *read_file(const char *path, long *size)
{
    FILE *f = fopen(path, "rb");
    if (!f) { perror(path); exit(2); }
    fseek(f, 0, SEEK_END);
    long n = ftell(f);
    fseek(f, 0, SEEK_SET);
    uint8_t *buffer = malloc(n);
    if (fread(buffer, 1, n, f) != (size_t)n) { perror("read"); exit(2); }
    fclose(f);
    *size = n;
    return buffer;
}

static int ends_with(const char *s, const char *suffix)
{
    size_t a = strlen(s), b = strlen(suffix);
    if (a < b) return 0;
    for (size_t i = 0; i < b; i++)
    {
        if (tolower((unsigned char)s[a - b + i]) != tolower((unsigned char)suffix[i])) return 0;
    }
    return 1;
}

int main(int argc, char **argv)
{
    if (argc != 3)
    {
        fprintf(stderr, "usage: oracle <image> <out.st>\n");
        return 1;
    }

    long size = 0;
    uint8_t *file = read_file(argv[1], &size);
    uint8_t *image = file;
    long imageSize = size;

    if (ends_with(argv[1], ".msa"))
    {
        image = MSA_UnCompress(file, &imageSize, size);
        if (!image) return 3;
    }
    else if (ends_with(argv[1], ".dim"))
    {
        image = DIM_Strip(file, &imageSize);
        if (!image) return 3;
    }

    FILE *out = fopen(argv[2], "wb");
    if (!out) { perror(argv[2]); return 2; }
    fwrite(image, 1, imageSize, out);
    fclose(out);
    printf("%ld\n", imageSize);
    return 0;
}
