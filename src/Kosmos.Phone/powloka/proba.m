// Ta sama biblioteka co na iPhonie, uruchomiona na macOS bez okna: rysuje
// na warstwie Metalu, której nikt nie widzi. Do --proba, bo karta symulatora
// iOS nie zna tablic tekstur i gry nie pokaże.
#import <QuartzCore/CAMetalLayer.h>

void fo_start(
    void* layer, int width, int height, const char* documents,
    int count, char** arguments, void (*ended)(const char*));

static void Ended(const char* problem) {
    if (problem) fprintf(stderr, "%s\n", problem);
    exit(problem ? 1 : 0);
}

int main(int count, char** arguments) {
    // Proporcje ekranu iPhone'a.
    const int width = 1560, height = 720;
    CAMetalLayer* layer = [CAMetalLayer layer];
    layer.bounds = CGRectMake(0, 0, width, height);
    layer.drawableSize = CGSizeMake(width, height);
    layer.displaySyncEnabled = NO;
    fo_start(
        (__bridge void*)layer, width, height,
        NSTemporaryDirectory().UTF8String, count, arguments, Ended);
    CFRunLoopRun();
    return 0;
}
