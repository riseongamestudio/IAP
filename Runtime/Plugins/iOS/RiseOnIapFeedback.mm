#import <AudioToolbox/AudioToolbox.h>
#import <UIKit/UIKit.h>

@interface ROIapFeedback : NSObject
@property(nonatomic) SystemSoundID success;
@property(nonatomic) SystemSoundID error;
@property(nonatomic, strong) UINotificationFeedbackGenerator* notification;
@end

@implementation ROIapFeedback
- (void)dealloc {
    if (_success) AudioServicesDisposeSystemSoundID(_success);
    if (_error) AudioServicesDisposeSystemSoundID(_error);
}
@end

static void ROIapOnMain(dispatch_block_t block) {
    if (NSThread.isMainThread) block();
    else dispatch_sync(dispatch_get_main_queue(), block);
}

extern "C" void* RiseOnIapFeedbackCreate(const char* success, const char* error) {
    __block ROIapFeedback* context;
    NSString* successPath = [NSString stringWithUTF8String:success];
    NSString* errorPath = [NSString stringWithUTF8String:error];
    ROIapOnMain(^{
        context = [ROIapFeedback new];
        SystemSoundID good = 0, bad = 0;
        OSStatus goodStatus = AudioServicesCreateSystemSoundID((__bridge CFURLRef)[NSURL fileURLWithPath:successPath], &good);
        OSStatus badStatus = AudioServicesCreateSystemSoundID((__bridge CFURLRef)[NSURL fileURLWithPath:errorPath], &bad);
        context.success = good;
        context.error = bad;
        if (goodStatus != noErr || badStatus != noErr) {
            NSLog(@"[RiseOnIap] Fake store sound load failed: %d, %d", (int)goodStatus, (int)badStatus);
            context = nil;
            return;
        }
        // Keep IsUISound at its default 1; never change the game's AVAudioSession.
        context.notification = [UINotificationFeedbackGenerator new];
        [context.notification prepare];
    });
    return (__bridge_retained void*)context;
}

extern "C" void RiseOnIapFeedbackPrepare(void* handle) {
    ROIapFeedback* context = (__bridge ROIapFeedback*)handle;
    ROIapOnMain(^{ [context.notification prepare]; });
}

extern "C" void RiseOnIapFeedbackPlay(void* handle, int cue) {
    ROIapFeedback* context = (__bridge ROIapFeedback*)handle;
    ROIapOnMain(^{
        AudioServicesPlaySystemSound(cue == 1 ? context.success : context.error);
        [context.notification notificationOccurred:cue == 1 ? UINotificationFeedbackTypeSuccess : UINotificationFeedbackTypeError];
    });
}

extern "C" void RiseOnIapFeedbackRelease(void* handle) {
    ROIapOnMain(^{
        ROIapFeedback* context = (__bridge_transfer ROIapFeedback*)handle;
        context.notification = nil;
    });
}
