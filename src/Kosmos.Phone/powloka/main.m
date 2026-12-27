// Powłoka iOS: okno z warstwą Metalu, dotyk i klawiatura. Cała gra jest
// w bibliotece Kosmos, a tu tylko zgłasza się zdarzenia do PhoneApp.cs.
#import <AVFAudio/AVFAudio.h>
#import <QuartzCore/CAMetalLayer.h>
#import <UIKit/UIKit.h>
#include <sys/resource.h>

void fo_start(
    void* layer, int width, int height, const char* documents,
    int count, char** arguments, void (*ended)(const char*));
int fo_test(int count, char** arguments);
void fo_resize(int width, int height, int inset, int island);
void fo_touch(int64_t finger, int phase, float x, float y);
void fo_type(uint16_t character);
int fo_typing(void);
void fo_active(int active);
void fo_others_play(int others);

static int argumentCount;
static char** givenArguments;

// Ostrzejszego obrazu na takim ekranie nie widać, a karta liczy go dłużej.
static const CGFloat MostPixelsPerPoint = 2;

static void Ended(const char* problem) {
    if (!problem) exit(0);
    NSString* text = [NSString stringWithUTF8String:problem];
    dispatch_async(dispatch_get_main_queue(), ^{
        UIAlertController* alert = [UIAlertController
            alertControllerWithTitle:@"Free Orbit" message:text
            preferredStyle:UIAlertControllerStyleAlert];
        [alert addAction:[UIAlertAction
            actionWithTitle:@"Zamknij" style:UIAlertActionStyleDefault
            handler:^(UIAlertAction* action) { exit(1); }]];
        UIWindow* window = UIApplication.sharedApplication.delegate.window;
        [window.rootViewController
            presentViewController:alert animated:YES completion:nil];
    });
}

@interface GameView : UIView <UIKeyInput>
@end

@implementation GameView {
    BOOL started;
    UIInterfaceOrientation placed;
}

+ (Class)layerClass { return CAMetalLayer.class; }

- (instancetype)initWithFrame:(CGRect)frame {
    self = [super initWithFrame:frame];
    self.multipleTouchEnabled = YES;
    self.contentScaleFactor =
        MIN(UIScreen.mainScreen.scale, MostPixelsPerPoint);
    [NSTimer scheduledTimerWithTimeInterval:0.1 repeats:YES
        block:^(NSTimer* timer) {
            [self showKeyboardWhenNeeded];
            // Obrót o pół obrotu nie zmienia rozmiaru, więc iOS o nim milczy.
            if (self->placed != [self turned]) [self setNeedsLayout];
        }];
    // iOS mówi o tym sam tylko przy powrocie do gry, a odtwarzacz można
    // włączyć i ze słuchawek.
    [NSTimer scheduledTimerWithTimeInterval:1 repeats:YES
        block:^(NSTimer* timer) {
            if (self->started) fo_others_play(
                AVAudioSession.sharedInstance.isOtherAudioPlaying);
        }];
    return self;
}

- (UIInterfaceOrientation)turned {
    return self.window.windowScene.interfaceOrientation;
}

// Telefony z wcięciem zamiast wyspy zostawiają z boku najwyżej 50 punktów.
- (int)islandWithInset:(CGFloat)inset {
    if (inset < 55) return 0;
    return placed == UIInterfaceOrientationLandscapeRight ? -1 : 1;
}

- (void)layoutSubviews {
    [super layoutSubviews];
    CGFloat scale = self.contentScaleFactor;
    int width = self.bounds.size.width * scale;
    int height = self.bounds.size.height * scale;
    CAMetalLayer* layer = (CAMetalLayer*)self.layer;
    layer.contentsScale = scale;
    layer.drawableSize = CGSizeMake(width, height);
    if (!started) {
        started = YES;
        NSString* documents = NSSearchPathForDirectoriesInDomains(
            NSDocumentDirectory, NSUserDomainMask, YES).firstObject;
        fo_start(
            (__bridge void*)layer, width, height, documents.UTF8String,
            argumentCount, givenArguments, Ended);
    }
    // Wyspa z kamerą jest raz po lewej, raz po prawej, więc miejsce zostaje
    // po obu stronach i nic nie skacze przy obracaniu telefonu.
    UIEdgeInsets safe = self.safeAreaInsets;
    CGFloat inset = MAX(safe.left, safe.right);
    placed = [self turned];
    fo_resize(width, height, inset * scale, [self islandWithInset:inset]);
}

- (void)safeAreaInsetsDidChange {
    [super safeAreaInsetsDidChange];
    [self setNeedsLayout];
}

- (void)report:(NSSet<UITouch*>*)touches phase:(int)phase {
    CGFloat scale = self.contentScaleFactor;
    for (UITouch* touch in touches) {
        CGPoint place = [touch locationInView:self];
        fo_touch(
            (int64_t)(__bridge void*)touch, phase,
            place.x * scale, place.y * scale);
    }
}

- (void)touchesBegan:(NSSet<UITouch*>*)touches withEvent:(UIEvent*)event {
    [self report:touches phase:0];
}

- (void)touchesMoved:(NSSet<UITouch*>*)touches withEvent:(UIEvent*)event {
    [self report:touches phase:1];
}

- (void)touchesEnded:(NSSet<UITouch*>*)touches withEvent:(UIEvent*)event {
    [self report:touches phase:2];
}

- (void)touchesCancelled:(NSSet<UITouch*>*)touches
               withEvent:(UIEvent*)event {
    [self report:touches phase:2];
}

- (void)showKeyboardWhenNeeded {
    BOOL needed = started && fo_typing() != 0;
    if (needed && !self.isFirstResponder) [self becomeFirstResponder];
    if (!needed && self.isFirstResponder) [self resignFirstResponder];
}

- (BOOL)canBecomeFirstResponder { return YES; }
- (BOOL)hasText { return YES; }
- (void)deleteBackward { fo_type(8); }

- (void)insertText:(NSString*)text {
    for (NSUInteger i = 0; i < text.length; i++)
        fo_type([text characterAtIndex:i]);
}

- (UITextAutocorrectionType)autocorrectionType {
    return UITextAutocorrectionTypeNo;
}

- (UITextAutocapitalizationType)autocapitalizationType {
    return UITextAutocapitalizationTypeNone;
}
@end

@interface GameController : UIViewController
@end

@implementation GameController
- (void)loadView {
    self.view = [[GameView alloc] initWithFrame:UIScreen.mainScreen.bounds];
}

- (BOOL)prefersStatusBarHidden { return YES; }

// Gdy gra chowa pasek domowy, iOS chowa z nim zawartość Dynamic Island, więc
// znikałby odtwarzacz muzyki. Pasek i tak jest przygaszony, bo gesty od
// krawędzi trafiają najpierw do gry.
- (BOOL)prefersHomeIndicatorAutoHidden { return NO; }

// Pierwszy ruch od krawędzi ma trafić do gry, a nie do systemu.
- (UIRectEdge)preferredScreenEdgesDeferringSystemGestures {
    return UIRectEdgeAll;
}

- (UIInterfaceOrientationMask)supportedInterfaceOrientations {
    return UIInterfaceOrientationMaskLandscape;
}
@end

@interface GameDelegate : UIResponder <UIApplicationDelegate>
@property(nonatomic, strong) UIWindow* window;
@end

@implementation GameDelegate
- (BOOL)application:(UIApplication*)application
    didFinishLaunchingWithOptions:(NSDictionary*)options {
    // Gra słychać także przy wyciszonym dzwonku, jak film, i nie zatrzymuje
    // muzyki z innego programu.
    [AVAudioSession.sharedInstance
        setCategory:AVAudioSessionCategoryPlayback
        withOptions:AVAudioSessionCategoryOptionMixWithOthers error:nil];
    [AVAudioSession.sharedInstance setActive:YES error:nil];
    application.idleTimerDisabled = YES;
    self.window =
        [[UIWindow alloc] initWithFrame:UIScreen.mainScreen.bounds];
    self.window.rootViewController = [GameController new];
    [self.window makeKeyAndVisible];
    return YES;
}

- (void)applicationWillResignActive:(UIApplication*)application {
    fo_active(0);
}

- (void)applicationDidBecomeActive:(UIApplication*)application {
    fo_active(1);
}
@end

// iOS daje na start 256 otwartych plików, a gra trzyma otwartą każdą mapę
// ze wszystkich modów.
static void AllowManyFiles(void) {
    struct rlimit limit;
    getrlimit(RLIMIT_NOFILE, &limit);
    limit.rlim_cur = MIN(limit.rlim_max, OPEN_MAX);
    setrlimit(RLIMIT_NOFILE, &limit);
}

int main(int count, char** arguments) {
    AllowManyFiles();
    // Jedna klatka przerwana przez system ma przepaść, a nie zamykać grę.
    setenv("MVK_CONFIG_RESUME_LOST_DEVICE", "1", 0);
    if (count > 1 && strcmp(arguments[1], "--test") == 0)
        return fo_test(count, arguments);
    argumentCount = count;
    givenArguments = arguments;
    @autoreleasepool {
        return UIApplicationMain(
            count, arguments, nil, NSStringFromClass(GameDelegate.class));
    }
}
